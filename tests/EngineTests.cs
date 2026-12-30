using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Web.Script.Serialization;
using ScreenEcho;
class EngineTests {
    static volatile EngineState state;static int sequence;static string dir;static readonly List<string> tests=new List<string>();
    static void Check(bool ok,string name){if(!ok)throw new Exception("FAIL: "+name);tests.Add("PASS: "+name);}
    static void Until(Func<bool> condition,string name,int ms=6000){long end=Native.Milliseconds+ms;while(Native.Milliseconds<end){if(condition())return;Thread.Sleep(20);}throw new Exception("TIMEOUT: "+name+" state="+(state==null?"null":new JavaScriptSerializer().Serialize(state.Apps)));}
    static long Command(string command){return Command(command,dir);}
    static long Command(string command,string directory){string text=command+"-"+(++sequence);string path=Path.Combine(directory,"command.txt");for(int attempt=0;;attempt++){try{File.WriteAllText(path,text);break;}catch(IOException){if(attempt>=20)throw;Thread.Sleep(20);}}long stamp=0;Until(delegate{try{string[] parts=File.ReadAllText(Path.Combine(directory,"ack.txt")).Split('|');return parts[0]==text&&long.TryParse(parts[1],out stamp);}catch{return false;}},command+" acknowledged");return stamp;}
    [STAThread] static int Main(string[] args){string output=args[0];dir=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"player-data");Directory.CreateDirectory(dir);File.WriteAllText(Path.Combine(dir,"command.txt"),"");string addedDir=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"player-data-added");Directory.CreateDirectory(addedDir);File.WriteAllText(Path.Combine(addedDir,"command.txt"),"");string childPath=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"TestPlayer.exe"),addedPath=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"TestPlayer.Added.exe");Process child=null,added=null;RoutingEngine engine=null;var measurements=new List<object>();
        try{var monitors=Native.Monitors();var endpoints=Audio.Endpoints();Check(monitors.Count>=2&&endpoints.Count>=2,"双屏 / 双输出测试条件");string defaultId=Audio.DefaultId(),other=endpoints.First(e=>e.Id!=defaultId).Id,format=Audio.FormatFingerprint();
            var config=new Settings();config.Bindings[monitors[0].Id]=defaultId;config.Bindings[monitors[1].Id]=other;config.Rules.Add(new AppRule{Path=childPath,Enabled=true});Store.Write("settings.json",config);Store.Write("recovery.json",new List<Recovery>{new Recovery{Path=Path.Combine(dir,"NotRunning.exe"),Role=0,Original="",LastWritten="historical-test",Written=new List<string>{"historical-test"}}});
            child=Process.Start(new ProcessStartInfo(childPath,"\""+dir+"\""){UseShellExecute=false});Thread.Sleep(700);engine=new RoutingEngine();engine.Changed+=s=>state=s;Until(()=>state!=null&&state.Running&&state.Apps.Count==1&&state.Apps[0].WindowTitle.Contains("首窗口")&&state.Apps[0].Status=="已验证活动音频会话","saved enabled rule starts at launch");Check(true,"启动后自动跟随已开启规则，无需点击开始");Check(true,"历史待恢复记录不阻止其他应用跟随");
            added=Process.Start(new ProcessStartInfo(addedPath,"\""+addedDir+"\""){UseShellExecute=false});Thread.Sleep(500);engine.Add(addedPath);Until(()=>state.Running&&state.Apps.Count==2&&state.Apps[1].Enabled&&state.Apps[1].Status=="已验证活动音频会话","adding while running routes new app");Command("move2",addedDir);Until(()=>Audio.Sessions().Any(s=>s.Pid==added.Id&&s.State==1&&s.EndpointId==other),"new app changes output while already following");Check(true,"跟随运行中新增应用并跨屏切换输出");engine.Rule(addedPath,false,false);Until(()=>state.Running&&!state.Apps[1].Enabled&&Audio.Sessions().Any(s=>s.Pid==added.Id&&s.State==1&&s.EndpointId==defaultId),"disabling one rule restores only that app");Check(true,"关闭单条自动跟随恢复其原输出，其他规则继续运行");engine.Rule(addedPath,true,false);Until(()=>state.Running&&state.Apps[1].Enabled&&Audio.Sessions().Any(s=>s.Pid==added.Id&&s.State==1&&s.EndpointId==other),"re-enabling rule routes immediately");Check(true,"重新开启自动跟随立即生效");engine.Remove(addedPath);Until(()=>state.Running&&state.Apps.Count==1&&Audio.Sessions().Any(s=>s.Pid==added.Id&&s.State==1&&s.EndpointId==defaultId),"remove rule restores while following");Check(true,"运行中移除规则恢复原输出");
            for(int i=0;i<4;i++){bool right=i%2==0;long moved=Command(right?"move2":"move1");string target=right?other:defaultId;Until(()=>Audio.Sessions().Any(s=>s.Pid==child.Id&&s.State==1&&s.EndpointId==target),"active audio moved");long observed=Native.Milliseconds-moved;Until(()=>state.Apps[0].Monitor==(right?"屏幕 2":"屏幕 1")&&state.Apps[0].ObservedMs>=0,"timing published");measurements.Add(new{Direction=right?"1→2":"2→1",MoveToActiveSessionMs=observed,SoftwareSubmitMs=state.Apps[0].SubmitMs,AdditionalVerificationMs=state.Apps[0].ObservedMs});}
            Check(measurements.Count==4,"原屏→第二屏→原屏连续往返两轮");
            Command("move2");Until(()=>Audio.Sessions().Any(s=>s.Pid==child.Id&&s.State==1&&s.EndpointId==other),"move before stream rebuild");
            Command("restartaudio");Until(()=>Audio.Sessions().Any(s=>s.Pid==child.Id&&s.State==1),"same PID audio restarted");Command("move1");Until(()=>Audio.Sessions().Any(s=>s.Pid==child.Id&&s.State==1&&s.EndpointId==defaultId),"return after same-PID stream rebuild");Check(true,"同一进程关闭并重建音频后仍可返回原屏输出");
            // Inject an old inventory format, not a device setting. The real next
            // scan must detect it and recover without changing hardware formats.
            engine.Post(delegate{var field=typeof(RoutingEngine).GetField("endpoints",BindingFlags.Instance|BindingFlags.NonPublic);var cached=(List<Endpoint>)field.GetValue(engine);field.SetValue(engine,cached.Select(e=>new Endpoint{Id=e.Id,Name=e.Name,Format="simulated-old-format"}).ToList());typeof(RoutingEngine).GetField("nextDevices",BindingFlags.Instance|BindingFlags.NonPublic).SetValue(engine,0L);});
            Until(()=>state.Log.Any(s=>s.Contains("检测到音频设备或采样格式变化"))&&state.Apps[0].Status=="已验证活动音频会话","same endpoint format cache invalidation");Check(true,"模拟同设备格式变化后重建缓存并恢复活动会话验证");
            Command("move2");Until(()=>Audio.Sessions().Any(s=>s.Pid==child.Id&&s.State==1&&s.EndpointId==other),"outbound after format invalidation");Command("move1");Until(()=>Audio.Sessions().Any(s=>s.Pid==child.Id&&s.State==1&&s.EndpointId==defaultId),"return after format invalidation");Check(true,"格式变化恢复后继续双向切换");
            Command("move2");Until(()=>state.Apps[0].Monitor=="屏幕 2"&&state.Apps[0].Status=="已验证活动音频会话","move before second window");Command("second");Thread.Sleep(1000);Check(state.Apps[0].WindowTitle.Contains("首窗口")&&state.Apps[0].Monitor=="屏幕 2","新增并聚焦第二窗口不抢占首窗口");
            engine.Rule(childPath,false,false);Until(()=>!state.Running&&!state.Apps[0].Enabled&&Audio.Sessions().Any(s=>s.Pid==child.Id&&s.State==1&&s.EndpointId==defaultId),"last rule off stops and restores");Check(true,"关闭最后一条规则停止跟随并恢复原输出");Command("move1");Thread.Sleep(400);Check(Audio.Sessions().Any(s=>s.Pid==child.Id&&s.State==1&&s.EndpointId==defaultId),"规则关闭后跨屏不再改动输出");engine.Rule(childPath,true,false);Until(()=>state.Running&&state.Apps[0].Monitor=="屏幕 1"&&state.Apps[0].Status=="已验证活动音频会话","rule on resumes automatically");
            Command("closefirst");Until(()=>state.Apps[0].WindowTitle.Contains("第二窗口"),"successor");Check(true,"关闭首窗口后剩余窗口接替");engine.Dispose();engine=null;Until(()=>Audio.Sessions().Any(s=>s.Pid==child.Id&&s.State==1&&s.EndpointId==defaultId),"exit restores output");state=null;engine=new RoutingEngine();engine.Changed+=s=>state=s;Until(()=>state!=null&&state.Running&&state.Apps.Count==1&&state.Apps[0].Enabled&&state.Apps[0].Status=="已验证活动音频会话","restart inherits enabled rule");Check(true,"重启软件后继承开启状态并自动跟随");
            engine.SetBinding(monitors[0].Id,other);Until(()=>Audio.Sessions().Any(s=>s.Pid==child.Id&&s.State==1&&s.EndpointId==other),"binding can change while following");engine.SetBinding(monitors[0].Id,defaultId);Until(()=>Audio.Sessions().Any(s=>s.Pid==child.Id&&s.State==1&&s.EndpointId==defaultId),"new binding routed back");Check(true,"跟随运行时可调整屏幕输出绑定");
            // 1.0 policy tests limit the eligible focus background to our dedicated
            // silent player only. No normal application or device master is changed.
            Until(()=>state.Sessions.Any(s=>s.Pid==added.Id&&s.State==1&&s.VolumeAvailable)&&state.Sessions.Any(s=>s.Pid==child.Id&&s.State==1&&s.VolumeAvailable),"two isolated app sessions");
            var background=state.Sessions.First(s=>s.Pid==added.Id&&s.State==1&&s.VolumeAvailable);
            var foreground=state.Sessions.First(s=>s.Pid==child.Id&&s.State==1&&s.VolumeAvailable);
            Func<AudioSession,float> volume=s=>Audio.Sessions(null,true,false).First(x=>x.Pid==s.Pid&&x.InstanceId==s.InstanceId&&x.EndpointId==s.EndpointId).Volume;
            float foregroundBefore=volume(foreground),backgroundBefore=volume(background);
            try{
                engine.SetSessionLevel(background.EndpointId,background.InstanceId,background.Pid,.8f,null);
                Until(()=>Math.Abs(volume(background)-.8f)<.025,"silent background set to test volume");
                engine.StartFocus(childPath,.5f,new[]{addedPath});
                Until(()=>state.FocusPath==childPath&&Math.Abs(volume(background)-.4f)<.025,"focus attenuates selected background");
                Check(Math.Abs(volume(foreground)-foregroundBefore)<.025,"Focus preserves selected foreground volume");
                Check(Store.Read("focus-recovery.json",new List<FocusRecovery>()).Any(r=>r.Pid==added.Id),"Focus writes recovery before reducing");
                engine.StopFocus();Until(()=>state.FocusPath==null&&Math.Abs(volume(background)-.8f)<.025,"focus restore");
                Check(true,"Ending focus restores original background level");
                engine.StartFocus(childPath,.5f,new[]{addedPath});Until(()=>Math.Abs(volume(background)-.4f)<.025,"focus again");
                Audio.ChangeSessionLevel(background.EndpointId,background.InstanceId,background.Pid,.55f,null);
                Thread.Sleep(700);engine.StopFocus();Until(()=>state.FocusPath==null,"manual edit focus ended");
                Check(Math.Abs(volume(background)-.55f)<.025,"Ending focus does not overwrite external manual volume");
                engine.SetAppLimit(addedPath,.3f);Until(()=>Math.Abs(volume(background)-.3f)<.025,"app limit clamps existing volume");
                engine.SetMixerVisible(false);Audio.ChangeSessionLevel(background.EndpointId,background.InstanceId,background.Pid,.9f,null);
                Until(()=>Math.Abs(volume(background)-.3f)<.025,"hidden app cap clamps external volume increase");
                Check(true,"Application cap is enforced in background and following continues");
                engine.SetSessionLevel(background.EndpointId,background.InstanceId,background.Pid,.9f,null);Thread.Sleep(600);
                Check(Math.Abs(volume(background)-.3f)<.025,"Mixer cannot exceed per-app maximum");
                engine.SetAppLimit(addedPath,null);Until(()=>!state.Settings.AppLimits.ContainsKey(addedPath),"remove limit");
                Check(Math.Abs(volume(background)-.3f)<.025,"Removing a cap never raises volume");
                engine.SetDeviceLimit("simulated-offline-test-device",.4f);
                Until(()=>state.Settings.DeviceLimits.ContainsKey("simulated-offline-test-device"),"offline device limit persists");
                Check(Math.Abs(state.Settings.DeviceLimits["simulated-offline-test-device"]-.4f)<.001,"Device-specific cap stored without altering real master levels");
                bool capWrite=false;engine.Post(delegate{
                    var flags=BindingFlags.NonPublic|BindingFlags.Instance;var f=typeof(RoutingEngine).GetField("levels",flags);var oldLevels=f.GetValue(engine);
                    try{f.SetValue(engine,new List<EndpointLevel>{new EndpointLevel{Id="simulated-offline-test-device",VolumeAvailable=true,Volume=.85f},new EndpointLevel{Id="control-device",VolumeAvailable=true,Volume=.8f}});
                        typeof(RoutingEngine).GetMethod("ApplyDeviceCaps",flags).Invoke(engine,new object[]{new Action<string,float?,bool?>((id,v,m)=>{capWrite=id=="simulated-offline-test-device"&&v.HasValue&&Math.Abs(v.Value-.4f)<.001&&!m.HasValue;})});
                    }finally{f.SetValue(engine,oldLevels);}
                });
                Until(()=>capWrite,"simulated device cap sends only target scalar, never mute");
                Check(true,"Device cap clamps only the selected simulated endpoint");
                engine.SetDeviceLimit("simulated-offline-test-device",null);
                Check(Audio.DefaultId()==defaultId&&Audio.FormatFingerprint()==format,"Volume policies do not change default device or format");
            }finally{
                engine.StopFocus();engine.SetAppLimit(addedPath,null);engine.SetDeviceLimit("simulated-offline-test-device",null);
                engine.SetSessionLevel(background.EndpointId,background.InstanceId,background.Pid,backgroundBefore,null);engine.SetMixerVisible(true);
            }
            Until(()=>Math.Abs(volume(background)-backgroundBefore)<.025,"isolated test app volume restored");
            // v0.5.0: test only the silent test player; never change endpoint master levels.
            Until(()=>state.Levels.Any(l=>l.Id==defaultId&&l.VolumeAvailable)&&state.Sessions.Any(s=>s.Pid==child.Id&&s.State==1&&s.VolumeAvailable),"mixer snapshot includes actual endpoint and session");
            var selected=state.Sessions.First(s=>s.Pid==child.Id&&s.State==1&&s.VolumeAvailable);
            try{
                engine.SetSessionLevel(selected.EndpointId,selected.InstanceId,selected.Pid,.37f,null);
                Until(()=>state.Sessions.Any(s=>s.InstanceId==selected.InstanceId&&s.VolumeAvailable&&Math.Abs(s.Volume-.37f)<.02f),"test session volume");
                engine.SetSessionLevel(selected.EndpointId,selected.InstanceId,selected.Pid,null,true);
                Until(()=>state.Sessions.Any(s=>s.InstanceId==selected.InstanceId&&s.VolumeAvailable&&s.Muted),"test session mute");
                Check(true,"Isolated app level and mute round-trip");
            }finally{engine.SetSessionLevel(selected.EndpointId,selected.InstanceId,selected.Pid,selected.Volume,selected.Muted);}
            Until(()=>state.Sessions.Any(s=>s.InstanceId==selected.InstanceId&&Math.Abs(s.Volume-selected.Volume)<.02f&&s.Muted==selected.Muted),"test session level restored");
            // Use identical WASAPI render path but generate zeros to avoid audible interruptions.
            int self=Process.GetCurrentProcess().Id;
            foreach(string endpoint in new[]{defaultId,other}){
                Exception playbackError=null;using(var cancel=new CancellationTokenSource()){
                    var tone=new Thread(delegate(){try{Audio.PlayDeviceTest(endpoint,true,cancel.Token);}catch(Exception ex){playbackError=ex;}});tone.IsBackground=true;tone.SetApartmentState(ApartmentState.MTA);tone.Start();
                    try{
                        Until(()=>Audio.Sessions().Any(s=>s.Pid==self&&s.State==1&&s.EndpointId==endpoint)||!tone.IsAlive,"silent test-tone stream becomes active on requested endpoint",4000);
                        Check(playbackError==null&&Audio.Sessions().Any(s=>s.Pid==self&&s.State==1&&s.EndpointId==endpoint),"Direct WASAPI test stream reaches selected endpoint");
                        Check(!Audio.Sessions().Any(s=>s.Pid==self&&s.State==1&&s.EndpointId!=endpoint),"No test stream on other endpoints");
                    }finally{cancel.Cancel();if(!tone.Join(6000))throw new Exception("Playback did not stop");}
                    Check(playbackError==null,"Device test stops cleanly");
                }
            }
            var testWatch=Stopwatch.StartNew();Audio.PlayDeviceTest(defaultId,true,CancellationToken.None);
            Check(testWatch.ElapsedMilliseconds>=800&&testWatch.ElapsedMilliseconds<5000,"Full test tone completes independently");
            bool missingRejected=false;try{Audio.PlayDeviceTest("simulated-offline-test-endpoint",true,CancellationToken.None);}catch(InvalidOperationException){missingRejected=true;}
            Check(missingRejected,"Unavailable test endpoint is rejected without fallback");
            Check(Audio.DefaultId()==defaultId&&Audio.FormatFingerprint()==format,"Device test preserves default output and formats");
            engine.SaveProfile("Test follow");
            Until(()=>state.Settings.Profiles.Any(p=>p.Name=="Test follow"),"profile saved");
            engine.SetRouteMode(childPath,"fixed",other);
            Until(()=>state.Apps[0].Mode=="fixed"&&state.Apps[0].ActualEndpoints.Contains(other),"fixed route to target");
            Command("move1");Thread.Sleep(500);
            Check(Audio.Sessions().Any(s=>s.Pid==child.Id&&s.State==1&&s.EndpointId==other),"Fixed output does not follow monitor");
            engine.SetTemporaryOutput(childPath,defaultId);
            Until(()=>state.Apps[0].TemporaryEndpoint==defaultId&&state.Apps[0].ActualEndpoints.Contains(defaultId),"temporary override");
            engine.SetTemporaryOutput(childPath,null);
            Until(()=>state.Apps[0].TemporaryEndpoint==null&&state.Apps[0].ActualEndpoints.Contains(other),"clear temporary override");
            Check(true,"Temporary output overrides and returns to rule");
            engine.PauseAutomation(true);Until(()=>state.Paused,"paused");
            Command("move1");Thread.Sleep(400);
            Check(Audio.Sessions().Any(s=>s.Pid==child.Id&&s.State==1&&s.EndpointId==other),"Pause preserves current output");
            engine.RestoreAllOutputs();
            Until(()=>state.Paused&&!state.Running&&Audio.Sessions().Any(s=>s.Pid==child.Id&&s.State==1&&s.EndpointId==defaultId),"restore all without deleting rules");
            Check(state.Apps[0].Enabled,"Restore keeps saved rules");
            engine.PauseAutomation(false);Until(()=>!state.Paused&&state.Apps[0].ActualEndpoints.Contains(other),"resume fixed rule");
            Check(true,"Resume restores previous automation");
            engine.SetFallback("device",defaultId);
            engine.SetRouteMode(childPath,"fixed","simulated-unavailable-device");
            Until(()=>state.Apps[0].RequestedEndpoint=="simulated-unavailable-device"&&state.Apps[0].ActualEndpoints.Contains(defaultId),"offline fallback to selected device");
            Check(true,"Offline target uses configured fallback");
            engine.SetRouteMode(childPath,"windows",null);
            Until(()=>!state.Apps[0].Enabled&&state.Apps[0].Mode=="windows"&&!state.Running,"Windows-managed mode");
            Check(true,"Windows-managed output releases app route");
            engine.LoadProfile("Test follow");
            Until(()=>state.Running&&state.Apps[0].Mode=="follow"&&state.Apps[0].Enabled,"load saved profile");
            engine.DeleteProfile("Test follow");
            Until(()=>!state.Settings.Profiles.Any(p=>p.Name=="Test follow"),"profile deleted");
            Check(true,"Profile restores rule and can be deleted");
            engine.Rule(childPath,false,false);Until(()=>!state.Running&&!state.Apps[0].Enabled,"rule disabled before restart");engine.Dispose();engine=null;
            var stale=Store.Read("recovery.json",new List<Recovery>());using(var policy=new AudioPolicy()){string written=AudioPolicy.Pack(other);foreach(int role in new[]{0,1})stale.Add(new Recovery{Path=childPath,Role=role,Original=policy.GetRaw(child.Id,role),LastWritten=written,Written=new List<string>{written}});Store.Write("recovery.json",stale);foreach(int role in new[]{0,1})policy.SetRaw(child.Id,role,written);}
            state=null;engine=new RoutingEngine();engine.Changed+=s=>state=s;Until(()=>state!=null&&state.Apps.Count==1&&!state.Apps[0].Enabled&&!state.Running&&state.RecoveryCount==1&&Audio.Sessions().Any(s=>s.Pid==child.Id&&s.State==1&&s.EndpointId==defaultId),"disabled rule auto-recovers stale route",10000);Check(true,"重启软件后继承关闭状态且不接管输出");Check(true,"无全局恢复按钮时自动处理关闭规则的历史恢复记录");Check(Audio.DefaultId()==defaultId,"独立测试进程看到的默认输出未改变");Check(Audio.FormatFingerprint()==format,"所有设备默认格式未改变");var remaining=Store.Read("recovery.json",new List<Recovery>());Check(remaining.Count==1&&remaining[0].LastWritten=="historical-test","本次路由恢复完成且历史记录保留");
            File.WriteAllText(output,new JavaScriptSerializer().Serialize(new{Tests=tests,Measurements=measurements,Devices=endpoints,Note="真实双屏小窗口，静音 WPF 播放器；格式变化用旧缓存注入模拟，未修改设备格式。非听感时延；应用和驱动不同，结果会变化。"}));return 0;
        }catch(Exception ex){File.WriteAllText(output,ex+Environment.NewLine+new JavaScriptSerializer().Serialize(measurements));return 1;}
        finally{if(engine!=null){engine.Dispose();}if(child!=null&&!child.HasExited){try{Command("exit");}catch{}if(!child.WaitForExit(2500))child.Kill();child.Dispose();}if(added!=null&&!added.HasExited){try{Command("exit",addedDir);}catch{}if(!added.WaitForExit(2500))added.Kill();added.Dispose();}}
    }
}
