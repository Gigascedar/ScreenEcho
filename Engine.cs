using System;
using System.Collections.Generic;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using Forms=System.Windows.Forms;

namespace ScreenEcho {
    public sealed class AppState {
        public string Path,Name,WindowTitle="等待窗口",Monitor="—",Status="保持原输出";
        public bool Enabled,Communications; public double SubmitMs=-1,ObservedMs=-1;
    }
    public sealed class EngineState {
        public Settings Settings; public List<MonitorInfo> Monitors;public List<Endpoint> Endpoints;
        public List<WindowInfo> Windows;public List<AppState> Apps;public string[] Log;
        public bool Running; public int RecoveryCount;
    }
    sealed class TrackedApp {
        public AppRule Rule;public WindowInfo Window;public AppState State=new AppState();
        public Settler Settler=new Settler();public string Target;public HashSet<int> Applied=new HashSet<int>();
        public long LastApply,ChangeStarted,RetryAfter;public int Attempts;public bool Pending,Reopened;
        public HashSet<int> Ignored=new HashSet<int>();
    }
    public sealed class RoutingEngine:IDisposable {
        readonly ConcurrentQueue<Action> commands=new ConcurrentQueue<Action>();
        readonly Thread worker;readonly ManualResetEvent finished=new ManualResetEvent(false);
        readonly List<TrackedApp> apps=new List<TrackedApp>();readonly Dictionary<IntPtr,long> firstSeen=new Dictionary<IntPtr,long>();
        readonly Queue<string> logs=new Queue<string>();Settings settings;List<Recovery> recovery;
        List<MonitorInfo> monitors=new List<MonitorInfo>();List<Endpoint> endpoints=new List<Endpoint>();List<WindowInfo> windows=new List<WindowInfo>();List<AudioSession> sessions=new List<AudioSession>();
        Dictionary<string,List<int>> groups=new Dictionary<string,List<int>>(StringComparer.OrdinalIgnoreCase);
        AudioPolicy policy;Forms.Timer timer;Forms.ApplicationContext context;Native.WinEventProc hookCallback;IntPtr locationHook,lifecycleHook;
        bool running,stopping,busy,dirtyWindows=true,autoStartRequested;long sequence,nextWindows,nextDevices,nextProcesses,nextSessions,nextPublish,nextPositions,nextRecovery,nextRestart,lastWindowScan;int sessionFailures;
        public event Action<EngineState> Changed;
        public RoutingEngine(){worker=new Thread(Run){IsBackground=true,Name="ScreenEcho routing"};worker.SetApartmentState(ApartmentState.STA);worker.Start();}
        public void Post(Action action){commands.Enqueue(action);}
        public void SetBinding(string id,string endpoint){Post(delegate{string old;if(settings.Bindings.TryGetValue(id,out old)&&Same(old,endpoint))return;settings.Bindings[id]=endpoint;Save();foreach(var a in apps.Where(a=>a.Rule.Enabled))ResetRoute(a);nextPositions=0;if(autoStartRequested&&!running)StartCore();else Publish();});}
        public void Add(string path){Post(delegate{if(string.IsNullOrEmpty(path)||apps.Any(a=>Same(a.Rule.Path,path)))return;var rule=new AppRule{Path=path};settings.Rules.Add(rule);apps.Add(NewApp(rule));Save();Log("已添加并开启自动跟随："+Path.GetFileName(path));autoStartRequested=true;ActivateRule();});}
        public void Remove(string path){Post(delegate{var a=apps.FirstOrDefault(x=>Same(x.Rule.Path,path));if(a==null)return;RestoreEntries(path,null);apps.Remove(a);settings.Rules.RemoveAll(x=>Same(x.Path,path));if(!apps.Any(x=>x.Rule.Enabled)){running=false;autoStartRequested=false;}RefreshTracking();Save();Log("已移除应用规则："+a.State.Name);Publish();});}
        public void Rule(string path,bool enabled,bool voice){Post(delegate{var a=apps.FirstOrDefault(x=>Same(x.Rule.Path,path));if(a==null)return;bool wasEnabled=a.Rule.Enabled,wasVoice=a.Rule.Communications;if(wasEnabled==enabled&&wasVoice==voice)return;
            if(!enabled&&wasEnabled){RestoreEntries(path,null);ResetRoute(a);a.State.Status="已停止跟随";}
            else if(enabled&&wasVoice&&!voice){RestoreEntries(path,2);ResetRoute(a);}
            else if(enabled){ResetRoute(a);}
            a.Rule.Enabled=enabled;a.Rule.Communications=voice;Save();
            if(enabled){autoStartRequested=true;ActivateRule();}
            else {if(!apps.Any(x=>x.Rule.Enabled)){running=false;autoStartRequested=false;}RefreshTracking();Log("已关闭自动跟随："+a.State.Name);Publish();}
        });}
        public void SetAppearance(double scale,string style,string color,bool motion){Post(delegate{
            settings.Scale=scale;
            settings.Style=VisualTheme.NormalizeStyle(style,settings.Glass);
            settings.Glass=settings.Style!=VisualTheme.Opaque;
            settings.GlassColor=VisualTheme.ColorHex(VisualTheme.ParseColor(color));
            settings.Motion=motion;
            if(motion)settings.MotionConfirmed=true;
            Save();Publish();
        });}
        public void SetDelay(int ms){Post(delegate{settings.DelayMs=Math.Max(40,Math.Min(500,ms));foreach(var a in apps)a.Settler.Reset();Save();Publish();});}
        public void SetCloseBehavior(bool keepRunning){Post(delegate{settings.KeepRunningOnClose=keepRunning;Save();Publish();});}
        public void Refresh(){Post(delegate{nextDevices=nextWindows=nextProcesses=nextSessions=nextPositions=0;dirtyWindows=true;foreach(var a in apps)ResetRoute(a);});}
        static bool Same(string a,string b){return string.Equals(a,b,StringComparison.OrdinalIgnoreCase);}
        static TrackedApp NewApp(AppRule rule){return new TrackedApp{Rule=rule,State=new AppState{Path=rule.Path,Name=Path.GetFileNameWithoutExtension(rule.Path),Enabled=rule.Enabled,Communications=rule.Communications}};}
        void Run(){try{
            settings=Store.Read("settings.json",new Settings());settings.DelayMs=Math.Max(40,Math.Min(500,settings.DelayMs));
            settings.Style=VisualTheme.NormalizeStyle(settings.Style,settings.Glass);
            settings.GlassColor=VisualTheme.ColorHex(VisualTheme.ParseColor(settings.GlassColor));
            if(!settings.MotionConfirmed)settings.Motion=false;
            recovery=Store.Read("recovery.json",new List<Recovery>());foreach(var r in recovery)if(r.Written==null)r.Written=new List<string>();
            foreach(var r in settings.Rules)apps.Add(NewApp(r));autoStartRequested=apps.Any(a=>a.Rule.Enabled);
            try{policy=new AudioPolicy();Log("输出路由接口已就绪。设备格式和麦克风保持不变。");}catch(Exception ex){Log("音频接口不可用："+ex.Message);}
            if(recovery.Count>0)Log("保留上次未恢复的路由记录；不阻止其他应用使用。对应应用重新打开后可恢复。");
            hookCallback=OnWindowEvent;
            locationHook=Native.SetWinEventHook(0x800B,0x800B,IntPtr.Zero,hookCallback,0,0,2);
            lifecycleHook=Native.SetWinEventHook(0x8000,0x8003,IntPtr.Zero,hookCallback,0,0,2);
            context=new Forms.ApplicationContext();timer=new Forms.Timer{Interval=100};timer.Tick+=delegate{Tick();};timer.Start();Tick();Forms.Application.Run(context);
        }catch(Exception ex){Store.Log("引擎异常："+ex);try{Log("启动失败："+ex.Message);Publish();}catch{}}
        finally{if(timer!=null){timer.Stop();timer.Dispose();}if(locationHook!=IntPtr.Zero)Native.UnhookWinEvent(locationHook);if(lifecycleHook!=IntPtr.Zero)Native.UnhookWinEvent(lifecycleHook);if(policy!=null)policy.Dispose();finished.Set();}}
        void OnWindowEvent(IntPtr hook,uint type,IntPtr hwnd,int obj,int child,uint thread,uint time){if(obj!=0||hwnd==IntPtr.Zero)return;if(type==0x800B){if(apps.Any(a=>a.Window!=null&&a.Window.Handle==hwnd))nextPositions=0;}else dirtyWindows=true;}
        void Log(string message){logs.Enqueue(DateTime.Now.ToString("HH:mm:ss  ")+message);while(logs.Count>80)logs.Dequeue();Store.Log(message);}
        void Save(){Store.Write("settings.json",settings);}
        void Tick(){if(busy||stopping)return;busy=true;try{
            Action action;while(commands.TryDequeue(out action))action();if(stopping)return;
            long now=Native.Milliseconds;
            // Position checks and routing always precede slow inventory and verification.
            if(running&&now>=nextPositions){PositionPass(now);nextPositions=now+(apps.Any(a=>a.Pending)?30:90);}
            if(now>=nextDevices){var ms=Native.Monitors();var es=Audio.Endpoints();bool audioChanged=AudioInventory.Changed(endpoints,es);bool changed=audioChanged||string.Join("|",ms.Select(m=>m.Id+m.Bounds))!=string.Join("|",monitors.Select(m=>m.Id+m.Bounds));bool hadDevices=endpoints.Count>0;monitors=ms;endpoints=es;nextDevices=now+(running?4000:8000);if(changed){foreach(var a in apps)ResetRoute(a);sessions.Clear();previousSessions.Clear();nextPositions=nextSessions=nextProcesses=nextPublish=0;if(audioChanged&&hadDevices){Log("检测到音频设备或采样格式变化，重新检测会话并应用屏幕绑定。");try{var fresh=new AudioPolicy();if(policy!=null)policy.Dispose();policy=fresh;}catch(Exception ex){Log("重连音频策略暂不可用："+ex.Message);}}}}
            if(now>=nextWindows||(dirtyWindows&&now-lastWindowScan>=(running?300:800))){dirtyWindows=false;Observe();lastWindowScan=now;nextWindows=now+(running?1500:4000);nextPublish=0;}
            if(running&&now>=nextProcesses){groups=Native.ProcessGroups(apps.Where(a=>a.Rule.Enabled).Select(a=>a.Rule.Path));nextProcesses=now+1200;}
            if(running&&now>=nextSessions){try{bool incomplete=false;sessions=Audio.Sessions(delegate(string id,Exception ex){incomplete=true;});if(incomplete){if(++sessionFailures==1)Log("音频设备正在重建，继续检测可用会话。");nextDevices=Math.Min(nextDevices,now+1000);}else sessionFailures=0;Verify(now);}catch(Exception ex){sessions.Clear();if(++sessionFailures==1)Log("会话检查暂不可用："+ex.Message);nextDevices=Math.Min(nextDevices,now+1000);}nextSessions=now+350;}
            if(now>=nextRecovery){foreach(var path in recovery.Where(r=>!apps.Any(a=>a.Rule.Enabled&&Same(a.Rule.Path,r.Path))).Select(r=>r.Path).Distinct(StringComparer.OrdinalIgnoreCase).ToList())RestoreEntries(path,null,false);nextRecovery=now+5000;}
            if(!running&&autoStartRequested&&policy!=null&&now>=nextRestart&&monitors.Any(m=>settings.Bindings.ContainsKey(m.Id)&&endpoints.Any(e=>e.Id==settings.Bindings[m.Id]))){nextRestart=now+5000;StartCore();}
            if(now>=nextPublish){Publish();nextPublish=now+(running?700:2400);}
        }catch(Exception ex){running=false;nextRestart=Native.Milliseconds+5000;Log("跟随暂不可用，稍后自动重试："+ex.Message);Publish();}finally{if(timer!=null){int interval=running?30:100;if(timer.Interval!=interval)timer.Interval=interval;}busy=false;}}
        void Observe(){windows=Native.Windows();foreach(var w in windows)if(!firstSeen.ContainsKey(w.Handle))firstSeen[w.Handle]=++sequence;
            foreach(var key in firstSeen.Keys.Where(k=>!Native.IsWindow(k)).ToList())firstSeen.Remove(key);
            foreach(var a in apps){var candidates=windows.Where(w=>Same(w.Path,a.Rule.Path)).OrderBy(w=>firstSeen[w.Handle]).ToList();IntPtr bound=a.Window==null?IntPtr.Zero:a.Window.Handle;
                bool alive=bound!=IntPtr.Zero&&Native.IsWindow(bound)&&Native.WindowPid(bound)==a.Window.Pid;
                var selected=Native.ChooseWindow(bound,candidates,alive);if(selected!=null){if(a.Window==null||a.Window.Handle!=selected.Handle){a.Settler.Reset();Log("跟踪窗口："+a.State.Name+" — "+selected.Title);}a.Window=selected;a.State.WindowTitle=selected.Title;}else if(!alive){a.Window=null;a.State.WindowTitle="等待应用窗口";}
                if(!running&&a.Window!=null){var m=Native.MonitorFor(a.Window.Handle,monitors);a.State.Monitor=m==null?"—":ScreenName(m);}
            }
        }
        string ScreenName(MonitorInfo m){return "屏幕 "+(monitors.IndexOf(m)+1);}
        void StartCore(){if(policy==null){Log("音频路由接口不可用。");Publish();return;}
            if(!apps.Any(a=>a.Rule.Enabled)){Log("先添加应用并开启跟随。");Publish();return;}
            if(!monitors.Any(m=>settings.Bindings.ContainsKey(m.Id)&&endpoints.Any(e=>e.Id==settings.Bindings[m.Id]))){Log("请先为显示器选择输出设备。");Publish();return;}
            running=true;nextPositions=nextProcesses=nextSessions=0;Observe();groups=Native.ProcessGroups(apps.Where(a=>a.Rule.Enabled).Select(a=>a.Rule.Path));sessions=Audio.Sessions();foreach(var a in apps)ResetRoute(a);
            Log("开始跟随 · "+settings.DelayMs+" ms 防抖 · "+(locationHook!=IntPtr.Zero?"窗口事件驱动":"轮询回退"));Publish();}
        void ResetRoute(TrackedApp a){a.Target=null;a.Applied.Clear();a.Settler.Reset();a.Attempts=0;a.RetryAfter=0;a.Ignored.Clear();a.Reopened=false;a.State.SubmitMs=a.State.ObservedMs=-1;}
        void RefreshTracking(){dirtyWindows=true;nextWindows=nextProcesses=nextSessions=nextPositions=nextPublish=0;
            Observe();if(running){groups=Native.ProcessGroups(apps.Where(a=>a.Rule.Enabled).Select(a=>a.Rule.Path));sessions=Audio.Sessions();}}
        void ActivateRule(){if(!running){StartCore();return;}RefreshTracking();Publish();}
        void PositionPass(long now){foreach(var a in apps){a.Pending=false;try{
            if(!a.Rule.Enabled){a.State.Status="保持原输出";continue;}
            if(a.Window==null||!Native.IsWindow(a.Window.Handle)){a.Settler.Reset();a.State.Status="等待应用窗口";continue;}
            if(Native.IsIconic(a.Window.Handle)){a.Settler.Reset();a.State.Status="最小化 · 保持输出";continue;}
            var m=Native.MonitorFor(a.Window.Handle,monitors);a.State.Monitor=m==null?"—":ScreenName(m);string target;
            if(m==null||!settings.Bindings.TryGetValue(m.Id,out target)||string.IsNullOrEmpty(target)){a.Settler.Reset();a.State.Status="屏幕未绑定 · 保持输出";continue;}
            if(!endpoints.Any(e=>e.Id==target)){a.Settler.Reset();a.State.Status="绑定设备离线 · 请重新选择输出";continue;}
            bool ready=a.Settler.Ready(target,now,settings.DelayMs);if(!ready){a.Pending=true;a.State.Status="正在跨屏…";continue;}
            bool changed=a.Target!=target;if(now<a.RetryAfter&&!changed)continue;if(changed){a.Ignored.Clear();a.RetryAfter=0;}
            List<int> family;if(!groups.TryGetValue(a.Rule.Path,out family))family=new List<int>{a.Window.Pid};
            var sessionIds=sessions.Where(s=>s.State!=2&&family.Contains(s.Pid)).Select(s=>s.Pid).Distinct().ToList();
            // Only actual audio owners and the main window are candidates. Chromium
            // sandbox / GPU / renderer siblings often reject audio policy calls.
            List<int> ids=PolicyCandidates.Select(sessionIds,a.Window.Pid).Where(id=>!a.Ignored.Contains(id)).ToList();
            bool newPid=ids.Any(id=>!a.Applied.Contains(id));
            // Retry cooldown applies only to unchanged routes. A new screen never waits for it.
            bool mismatch=sessions.Any(s=>ids.Contains(s.Pid)&&s.State==1&&s.EndpointId!=target);
            if(!RouteTiming.ShouldSubmit(changed,newPid,mismatch,a.Attempts,now-a.LastApply))continue;
            if(changed){a.ChangeStarted=a.Settler.Since;a.Target=target;a.Attempts=0;a.Reopened=false;a.Applied.Clear();a.State.SubmitMs=a.State.ObservedMs=-1;}
            bool reopen=!changed&&mismatch&&a.Attempts>=2&&!a.Reopened;
            bool submitted=Apply(a,ids,target,reopen);a.LastApply=Native.Milliseconds;a.Attempts++;if(submitted){a.State.SubmitMs=a.LastApply-a.ChangeStarted;a.State.Status="已提交 · 等待会话迁移";nextSessions=0;}else a.State.Status="等待可路由的音频会话 · 请开始播放";
        }catch(Exception ex){a.RetryAfter=Native.Milliseconds+5000;a.State.Status="此应用切换失败 · 查看运行日志";Log(a.State.Name+" 路由失败（其他应用继续）：0x"+ex.HResult.ToString("X8")+" "+ex.Message);}}}
        bool Apply(TrackedApp a,List<int> ids,string target,bool reopen){ids=ids.Where(id=>Same(Native.ProcessPath(id),a.Rule.Path)).ToList();if(ids.Count==0)return false;int[] roles=a.Rule.Communications?new[]{0,1,2}:new[]{0,1};bool journalChanged=false;
            var candidates=PolicyCandidates.Read(ids,roles,policy.GetRaw,delegate(int pid,Exception ex){if(a.Ignored.Add(pid))Log(a.State.Name+" 跳过未注册或不可访问的音频进程 PID "+pid+"（0x"+ex.HResult.ToString("X8")+"）");});
            if(candidates.Count==0)return false;
            foreach(int role in roles){var entry=recovery.FirstOrDefault(e=>Same(e.Path,a.Rule.Path)&&e.Role==role);if(entry==null){var original=candidates.Select(c=>c.Original[role]).Distinct().ToList();if(original.Count!=1)throw new InvalidOperationException(a.State.Name+" 的音频进程使用不同原路由，暂不接管");entry=new Recovery{Path=a.Rule.Path,Role=role,Original=original[0]};recovery.Add(entry);journalChanged=true;}
                string raw=AudioPolicy.Pack(target);if(entry.LastWritten!=raw){entry.LastWritten=raw;journalChanged=true;}if(!entry.Written.Contains(raw)){entry.Written.Add(raw);journalChanged=true;}if(reopen&&!entry.Written.Contains("")){entry.Written.Add("");journalChanged=true;}}
            if(journalChanged)Store.Write("recovery.json",recovery);
            if(reopen){a.Reopened=true;Log(a.State.Name+" 活动会话未迁移，重建该应用的播放路由。");}
            bool submitted=false;foreach(var candidate in candidates){int id=candidate.Pid;try{RouteWriter.Submit(candidate,roles,AudioPolicy.Pack(target),reopen,policy.SetRaw);a.Applied.Add(id);submitted=true;}catch(Exception ex){if(PolicyCandidates.Unavailable(ex)||!Same(Native.ProcessPath(id),a.Rule.Path)){a.Ignored.Add(id);continue;}throw;}}
            if(submitted)Log(a.State.Name+" → "+endpoints.First(e=>e.Id==target).Name+" · 音频 PID "+string.Join(",",candidates.Select(c=>c.Pid))+" · 提交 "+(Native.Milliseconds-a.ChangeStarted)+" ms");return submitted;}
        HashSet<string> previousSessions=new HashSet<string>();
        void Verify(long now){var discovered=new HashSet<string>(sessions.Where(s=>s.State!=2).Select(SessionKey));var fresh=sessions.Where(s=>s.State!=2&&!previousSessions.Contains(SessionKey(s))).ToList();foreach(var a in apps){foreach(var s in fresh)a.Ignored.Remove(s.Pid);
            if(!a.Rule.Enabled||a.Target==null||now<a.RetryAfter)continue;List<int> ids;if(!groups.TryGetValue(a.Rule.Path,out ids))continue;var active=sessions.Where(s=>ids.Contains(s.Pid)&&s.State==1).ToList();
            if(active.Count==0){a.State.Status=a.Applied.Count>0?"已设置 · 等待播放":"等待可路由的音频会话 · 请开始播放";continue;}
            if(active.All(s=>s.EndpointId==a.Target)){if(a.State.ObservedMs<0)a.State.ObservedMs=Native.Milliseconds-a.LastApply;a.State.Status="已验证活动音频会话";}
            else {foreach(var s in fresh.Where(s=>ids.Contains(s.Pid)&&s.State==1&&s.EndpointId!=a.Target))a.Applied.Remove(s.Pid);a.State.ObservedMs=-1;
                if(active.Any(s=>s.EndpointId==a.Target))a.State.Status="部分会话使用其他设备";
                else a.State.Status=a.Attempts>=3?"应用尚未接受切换 · 定期重试":"等待应用迁移音频…";}
        }previousSessions=discovered;}
        static string SessionKey(AudioSession s){return s.Pid+"|"+s.EndpointId+"|"+s.InstanceId;}
        void RestoreEntries(string path,int? role,bool logMissing=true){if(policy==null)return;foreach(var entry in recovery.Where(e=>(path==null||Same(e.Path,path))&&(!role.HasValue||e.Role==role.Value)).ToList()){var ids=Native.ProcessIds(entry.Path);if(ids.Count==0){if(logMissing)Log("等待重新打开后恢复："+Path.GetFileName(entry.Path));continue;}bool failed=false,sawValid=false;
            foreach(int id in ids){try{if(!Same(Native.ProcessPath(id),entry.Path))continue;string raw=policy.GetRaw(id,entry.Role);sawValid=true;if(raw==entry.LastWritten||entry.Written.Contains(raw))policy.SetRaw(id,entry.Role,entry.Original);else if(raw!=entry.Original)Log("保留后续外部修改："+Path.GetFileName(entry.Path));}catch(Exception ex){if(PolicyCandidates.Unavailable(ex)||Native.ProcessPath(id)==null)continue;failed=true;Log("恢复失败："+ex.Message);}}
            if(!failed&&sawValid){recovery.Remove(entry);Store.Write("recovery.json",recovery);}}}
        void RestoreCore(){running=false;RestoreEntries(null,null);
            foreach(var a in apps){a.Target=null;a.Applied.Clear();a.State.Status="已停止跟随";a.Settler.Reset();}Log(recovery.Count==0?"原应用输出已恢复。":"仍有待恢复记录，已保存。");}
        void Publish(){var handler=Changed;if(handler==null||settings==null)return;
            var snapshot=new Settings{Bindings=new Dictionary<string,string>(settings.Bindings),Rules=settings.Rules.Select(r=>new AppRule{Path=r.Path,Enabled=r.Enabled,Communications=r.Communications}).ToList(),DelayMs=settings.DelayMs,Scale=settings.Scale,Glass=settings.Glass,Motion=settings.Motion,MotionConfirmed=settings.MotionConfirmed,Style=settings.Style,GlassColor=settings.GlassColor,KeepRunningOnClose=settings.KeepRunningOnClose};
            var appSnapshot=apps.Select(a=>new AppState{Path=a.State.Path,Name=a.State.Name,WindowTitle=a.State.WindowTitle,Monitor=a.State.Monitor,Status=a.State.Status,Enabled=a.Rule.Enabled,Communications=a.Rule.Communications,SubmitMs=a.State.SubmitMs,ObservedMs=a.State.ObservedMs}).ToList();
            // Inventory lists are replaced, never modified after publication.
            handler(new EngineState{Settings=snapshot,Monitors=monitors,Endpoints=endpoints,Windows=windows,Apps=appSnapshot,Log=logs.Reverse().ToArray(),Running=running,RecoveryCount=recovery.Count});}
        public void Shutdown(Action done){Post(delegate{try{RestoreCore();Save();}catch(Exception ex){Log("退出恢复未完成："+ex.Message);}finally{stopping=true;context.ExitThread();if(done!=null)done();}});}
        public void Dispose(){if(!finished.WaitOne(0)){Shutdown(null);finished.WaitOne(5000);}}
    }
    public static class RouteTiming {
        public static bool ShouldSubmit(bool changed,bool newPid,bool mismatch,int attempts,long elapsed){return changed||newPid||(mismatch&&elapsed>=(attempts<3?900:10000));}
    }
    public static class AudioInventory {
        public static bool Changed(List<Endpoint> before,List<Endpoint> after){if(before.Count!=after.Count)return true;foreach(var e in after){var old=before.FirstOrDefault(p=>p.Id==e.Id);if(old==null||e.Format!=null&&old.Format!=null&&e.Format!=old.Format)return true;if(e.Format==null)e.Format=old.Format;}return false;}
    }
    public static class RouteWriter {
        public static void Submit(RouteProcess candidate,int[] roles,string target,bool reopen,Action<int,int,string> write){foreach(int role in roles){
            // A persisted preference is not proof that the live stream reached it.
            // Reassert it even when the stored string already matches. One bounded
            // repair can clear/reapply this app's roles after stream invalidation.
            if(reopen&&candidate.Original[role]==target){try{write(candidate.Pid,role,"");}finally{write(candidate.Pid,role,target);}}
            else write(candidate.Pid,role,target);
        }}
    }
    public sealed class RouteProcess {public int Pid;public Dictionary<int,string> Original=new Dictionary<int,string>();}
    public static class PolicyCandidates {
        public static List<int> Select(IEnumerable<int> audioOwners,int windowPid){return audioOwners.Concat(new[]{windowPid}).Where(p=>p>0).Distinct().ToList();}
        public static bool Unavailable(Exception ex){return ex.HResult==unchecked((int)0x80070057)||ex.HResult==unchecked((int)0x80070490)||ex.HResult==unchecked((int)0x80070005);}
        public static List<RouteProcess> Read(IEnumerable<int> pids,int[] roles,Func<int,int,string> read,Action<int,Exception> skipped){var result=new List<RouteProcess>();foreach(int pid in pids){try{var p=new RouteProcess{Pid=pid};foreach(int role in roles)p.Original[role]=read(pid,role);result.Add(p);}catch(Exception ex){if(!Unavailable(ex))throw;if(skipped!=null)skipped(pid,ex);}}return result;}
    }
}
