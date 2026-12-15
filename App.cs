using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Media;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace ScreenEcho {
    public static class Program {
        [STAThread] public static void Main(string[] args) {
            try {
                if(args.Length>0&&args[0]=="--self-test"){SelfTest(args.Length>1?args[1]:"self-test.json");return;}
                if(args.Length>0&&args[0]=="--silent-audio"){SilentAudio();return;}
                if(args.Length>0&&args[0]=="--routing-test"){RoutingTest(args[1]);return;}
                bool preview=Store.IsPreview;
                bool created;using(var mutex=new Mutex(true,"Local\\ScreenSound-Prototype-01"+(preview?"-preview":""),out created)){if(!created){if(args.Length==0||args[0]!="--startup")MessageBox.Show("ScreenEcho 已在运行，请从系统托盘打开。","ScreenEcho");return;}Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);if(!preview)try{new StartupRegistration().RefreshPath();}catch(Exception ex){Store.Log("刷新开机自启动路径失败："+ex.Message);}var ui=new System.Windows.Application();ui.ShutdownMode=System.Windows.ShutdownMode.OnMainWindowClose;var shell=new Shell(preview);if(args.Length>0&&args[0]=="--startup")shell.Loaded+=delegate{shell.Hide();};ui.Run(shell);}
            }catch(Exception ex){Store.Log(ex.ToString());if(args.Length>0){string output=args.Length>1?args[1]:"test-error.txt";File.WriteAllText(output,ex.ToString());Environment.ExitCode=1;}else MessageBox.Show(ex.Message,"ScreenEcho 启动失败",MessageBoxButtons.OK,MessageBoxIcon.Error);}
        }
        static void Check(bool ok,string name,List<string> tests){if(!ok)throw new Exception("FAIL: "+name);tests.Add("PASS: "+name);}
        static void SelfTest(string output){var tests=new List<string>();var ms=new List<MonitorInfo>{new MonitorInfo{Id="left",Bounds=new Rectangle(-1920,0,1920,1080)},new MonitorInfo{Id="right",Bounds=new Rectangle(0,0,2560,1440)}};
            Check(Native.LargestIntersection(new Rectangle(-400,100,1000,700),ms).Id=="right","跨屏按最大交集 / 负坐标",tests);
            Check(Native.LargestIntersection(new Rectangle(-1800,50,600,400),ms).Id=="left","小窗口",tests);
            Check(Native.LargestIntersection(new Rectangle(0,0,2560,1440),ms).Id=="right","全屏",tests);
            var many=new List<MonitorInfo>{new MonitorInfo{Id="one",Bounds=new Rectangle(0,0,1920,1080)},new MonitorInfo{Id="two",Bounds=new Rectangle(1920,0,1920,1080)},new MonitorInfo{Id="three",Bounds=new Rectangle(3840,0,1920,1080)},new MonitorInfo{Id="four",Bounds=new Rectangle(5760,0,1920,1080)}};
            Check(Native.LargestIntersection(new Rectangle(6100,100,600,500),many).Id=="four","四屏布局按目标显示器定位",tests);
            Check(Native.LargestIntersection(new Rectangle(9000,0,100,100),ms)==null,"离屏不切换",tests);
            var s=new Settler();Check(!s.Ready("a",0,120)&&!s.Ready("a",119,120)&&s.Ready("a",120,120)&&!s.Ready("b",121,120),"120ms 防抖与跨边界复位",tests);s.Reset();Check(!s.Ready("b",500,120),"最小化/离线后重新防抖",tests);Check(RouteTiming.ShouldSubmit(true,false,true,3,10),"新屏幕切换不受上次重试间隔阻挡",tests);Check(!RouteTiming.ShouldSubmit(false,false,true,1,100)&&RouteTiming.ShouldSubmit(false,false,true,1,900)&&!RouteTiming.ShouldSubmit(false,false,true,3,2000)&&RouteTiming.ShouldSubmit(false,false,true,3,10000)&&!RouteTiming.ShouldSubmit(false,false,false,10,60000),"快速重试后低频恢复，已匹配会话不反复写入",tests);
            Check(AudioInventory.Changed(new List<Endpoint>{new Endpoint{Id="same",Format="24bit"}},new List<Endpoint>{new Endpoint{Id="same",Format="32bit"}}),"同设备编号的采样格式变化能触发重建",tests);
            Check(!AudioInventory.Changed(new List<Endpoint>{new Endpoint{Id="same",Format="32bit"}},new List<Endpoint>{new Endpoint{Id="same",Format=null}}),"格式暂不可读不会造成反复重建",tests);
            var stalePolicy=new RouteProcess{Pid=123,Original=new Dictionary<int,string>{{0,"target"},{1,"target"}}};var writes=new List<string>();
            RouteWriter.Submit(stalePolicy,new[]{0,1},"target",false,delegate(int pid,int role,string raw){writes.Add(role+":"+raw);});Check(writes.SequenceEqual(new[]{"0:target","1:target"}),"策略已相同但会话未迁移时仍实际提交",tests);
            writes.Clear();RouteWriter.Submit(stalePolicy,new[]{0,1},"target",true,delegate(int pid,int role,string raw){writes.Add(role+":"+raw);});Check(writes.SequenceEqual(new[]{"0:","0:target","1:","1:target"}),"局部恢复只重建所选应用的播放角色",tests);
            writes.Clear();try{RouteWriter.Submit(stalePolicy,new[]{0},"target",true,delegate(int pid,int role,string raw){writes.Add(raw);if(raw=="")throw new InvalidOperationException("模拟设备重建");});}catch(InvalidOperationException){}Check(writes.SequenceEqual(new[]{"","target"}),"恢复中途出错仍尝试重新设置目标设备",tests);
            var first=new WindowInfo{Handle=new IntPtr(101)};var second=new WindowInfo{Handle=new IntPtr(102)};
            Check(Native.ChooseWindow(IntPtr.Zero,new List<WindowInfo>{first,second},false)==first,"首次绑定最早观察到的窗口",tests);
            Check(Native.ChooseWindow(first.Handle,new List<WindowInfo>{second,first},true)==first,"新增窗口或焦点改变不抢占首窗口",tests);
            Check(Native.ChooseWindow(first.Handle,new List<WindowInfo>{second},true)==null,"原窗口仍存活但暂不可见时不抢占",tests);
            Check(Native.ChooseWindow(first.Handle,new List<WindowInfo>{second},false)==second,"首窗口关闭后剩余窗口接替",tests);
            int skipped=0;var eligible=PolicyCandidates.Read(new[]{11,22,33},new[]{0,1,2},delegate(int pid,int role){if(pid!=22)throw new ArgumentException("No audio registration");return "original-"+role;},delegate{skipped++;});
            Check(eligible.Count==1&&eligible[0].Pid==22&&eligible[0].Original.Count==3&&skipped==2,"跳过无音频注册的辅助进程，保留有效音频进程及三种角色",tests);
            Check(PolicyCandidates.Select(new[]{22,22,44},22).SequenceEqual(new[]{22,44}),"音频会话所有者优先，PID 去重，不枚举无关辅助进程",tests);
            using(var p=new AudioPolicy()){var devices=Audio.Endpoints();var sessions=Audio.Sessions();var monitors=Native.Monitors();string original=p.GetRaw(Process.GetCurrentProcess().Id,1);Check(devices.Count>0,"输出设备枚举",tests);Check(monitors.Count>0,"显示器枚举",tests);Check(original!=null,"读取当前应用路由 / Windows 内部接口可用",tests);
                var data=new{Tests=tests,PolicyInterface=p.Variant,Monitors=monitors,Endpoints=devices,DefaultOutput=Audio.DefaultId(),SessionCount=sessions.Count,WindowCount=Native.Windows().Count,Note="只读测试，未修改任何路由或音频格式"};File.WriteAllText(output,new JavaScriptSerializer().Serialize(data),Encoding.UTF8);}
        }
        static void SilentAudio() {
            string path=Path.Combine(Path.GetTempPath(), "ScreenEcho-silent-"+Process.GetCurrentProcess().Id+".wav");
            using(var w=new BinaryWriter(File.Create(path))) {
                int bytes=48000*2*30; w.Write(Encoding.ASCII.GetBytes("RIFF"));w.Write(36+bytes);w.Write(Encoding.ASCII.GetBytes("WAVEfmt "));w.Write(16);w.Write((short)1);w.Write((short)1);w.Write(48000);w.Write(96000);w.Write((short)2);w.Write((short)16);w.Write(Encoding.ASCII.GetBytes("data"));w.Write(bytes);w.Write(new byte[bytes]);
            }
            var player=new System.Windows.Media.MediaPlayer();
            try {player.Open(new Uri(path));player.Volume=0;player.Play();var until=DateTime.UtcNow.AddSeconds(20);while(DateTime.UtcNow<until){Application.DoEvents();Thread.Sleep(20);}}
            finally {player.Close();File.Delete(path);}
        }
        static string IndependentDefault(){string probe=Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"..","tests","DefaultProbe.exe"));using(var proc=Process.Start(new ProcessStartInfo(probe){UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true})){string result=proc.StandardOutput.ReadToEnd();proc.WaitForExit();if(proc.ExitCode!=0)throw new Exception("独立默认设备检查失败");return result;}}
        static void RoutingTest(string output){var results=new List<string>();string beforeFormats=Audio.FormatFingerprint();string beforeDefault=IndependentDefault();var target=Audio.Endpoints().FirstOrDefault(e=>e.Id!=beforeDefault);if(target==null)throw new Exception("需要两个可用输出设备");Process child=null;using(var p=new AudioPolicy()){string[] originals=null;try{child=Process.Start(new ProcessStartInfo(Application.ExecutablePath,"--silent-audio"){UseShellExecute=false,CreateNoWindow=true});Thread.Sleep(1500);originals=new[]{p.GetRaw(child.Id,0),p.GetRaw(child.Id,1)};for(int role=0;role<2;role++)p.Set(child.Id,role,target.Id);bool observed=false;for(int i=0;i<12;i++){Thread.Sleep(400);if(Audio.Sessions().Any(s=>s.Pid==child.Id&&s.State==1&&s.EndpointId==target.Id)){observed=true;break;}}File.WriteAllText(output+".details.json",new JavaScriptSerializer().Serialize(new{Pid=child.Id,Target=target,Policy=p.GetRaw(child.Id,1),Sessions=Audio.Sessions()}));Check(observed,"独立静音测试进程的活动音频会话迁移到另一输出设备",results);Check(IndependentDefault()==beforeDefault,"独立进程验证系统默认输出保持不变",results);Check(Audio.FormatFingerprint()==beforeFormats,"所有输出设备的默认格式 blob 保持不变",results);for(int role=0;role<2;role++)p.SetRaw(child.Id,role,originals[role]);Check(p.GetRaw(child.Id,0)==originals[0]&&p.GetRaw(child.Id,1)==originals[1],"测试应用原路由恢复",results);File.WriteAllText(output,new JavaScriptSerializer().Serialize(new{Tests=results,Target=target.Name,Note="仅测试本工具的静音子进程；Chrome/游戏/Discord 尚需实际播放验证"}),Encoding.UTF8);}finally{if(child!=null){if(!child.HasExited){if(originals!=null)for(int role=0;role<2;role++)p.SetRaw(child.Id,role,originals[role]);child.Kill();child.WaitForExit();string temp=Path.Combine(Path.GetTempPath(),"ScreenEcho-silent-"+child.Id+".wav");if(File.Exists(temp))File.Delete(temp);}child.Dispose();}}}}
    }
}

