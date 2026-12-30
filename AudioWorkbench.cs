using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace ScreenEcho {
    public sealed partial class Shell {
        static readonly Brush Copper=Theme.Brush("#D6B691"), Teal=Theme.Brush("#92BDB7"), Violet=Theme.Brush("#B5A8C4"), Green=Theme.Brush("#A6C3A9"), Amber=Theme.Brush("#D3AA85"), PanelStroke=Theme.Brush("#46464C");
        sealed class MixerWidget {
            public Slider Slider; public TextBlock Value; public Button Mute; public ProgressBar Meter; public long IgnoreUntil;
            public Action<float?,bool?> Write; public string Key; public bool Muted,Available;
        }
        readonly Dictionary<string,MixerWidget> mixerWidgets=new Dictionary<string,MixerWidget>();
        readonly Dictionary<string,TextBlock[]> routeLabels=new Dictionary<string,TextBlock[]>();
        readonly Dictionary<string,TextBlock[]> ruleLabels=new Dictionary<string,TextBlock[]>();
        ScrollViewer mixScroll; double mixOffset; bool mixUpdating,activeOnly=true; Button pauseAction; TextBlock workSummary;
        FormsMenuState trayState;
        sealed class FormsMenuState { public System.Windows.Forms.ToolStripMenuItem Pause; }
        Brush DeviceAccent(string id){var e=state==null?null:state.Endpoints.FirstOrDefault(x=>x.Id==id);return e==null?Violet:e.DefaultMultimedia?Copper:e.DefaultCommunications?Violet:Teal;}
        string NameOf(string id) {
            if(string.IsNullOrEmpty(id))return "未绑定";
            var e=state==null?null:state.Endpoints.FirstOrDefault(x=>x.Id==id);return e==null?"离线设备":e.Name;
        }
        static string SessionKey(AudioSession s){return "s|"+s.EndpointId+"|"+s.Pid+"|"+s.InstanceId;}
        string ExtraStructure(){
            if(state==null)return "";
            var st=state.Settings;
            string shared="|"+st.FallbackMode+st.FallbackEndpoint+"|"+string.Join(";",st.Profiles.Select(p=>p.Name));
            if(page==0)return shared+"|"+string.Join(";",state.Monitors.Select(m=>m.Bounds.ToString()))+"|"+string.Join(";",MixerSessions().Select(SessionKey).OrderBy(x=>x));
            if(page==2)return shared+"|"+string.Join(";",state.Apps.Select(a=>a.Mode+a.FixedEndpoint+a.TemporaryEndpoint+a.Enabled));
            return shared;
        }
        List<AudioSession> MixerSessions(){return state==null?new List<AudioSession>():state.Sessions.Where(s=>s.Pid>0&&s.State!=2&&(!activeOnly||s.State==1)&&!string.IsNullOrEmpty(s.InstanceId)).OrderBy(s=>s.Name).ToList();}
        void ClearWorkbench(){
            if(mixScroll!=null)mixOffset=mixScroll.VerticalOffset;
            mixScroll=null; testButtons.Clear();testLabels.Clear();mixerWidgets.Clear();routeLabels.Clear();ruleLabels.Clear();pauseAction=null;workSummary=null;
        }
        Button Compact(string name, Action action,double width,Brush color=null){var b=Button(name,action,width);b.Height=32;b.FontSize=11;b.Padding=new Thickness(8,2,8,2);if(color!=null){b.Foreground=color;b.BorderBrush=color;}return b;}
        TextBlock Label(string t,double size,double width=0,Brush color=null){var x=Theme.Label(t,size,color);if(width>0)x.Width=width;x.ToolTip=t;return x;}
        Border FlatPanel(Brush fill,Brush border,double radius){return new Border{Background=fill,BorderBrush=border,BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(radius)};}
        void Workbench(){
            Put(content,Compact("聚焦 / 限音",delegate{page=6;BuildPage();},105,Violet),532,8);
            Put(content,Compact(state!=null&&state.Paused?"继续跟随":"暂停跟随",delegate{if(state!=null)engine.PauseAutomation(!state.Paused);},100,Copper),644,8);
            pauseAction=(Button)content.Children[content.Children.Count-1];
            Put(content,Compact("恢复原输出",delegate{engine.RestoreAllOutputs();},106),758,8);
            var left=Card(424,177,10);var l=new Canvas();left.Content(l);Put(content,left,0,82);
            Put(l,Label("屏幕拓扑",14,0,Copper),16,12);Put(l,Label("按真实位置排列",10,0,Theme.Muted),320,15);
            var map=new Canvas{Width=398,Height=121,ClipToBounds=true,Background=Theme.Brush("#1C2025")};var mapbox=FlatPanel(Theme.Brush("#1C2025"),PanelStroke,8);mapbox.Child=map;mapbox.Width=398;mapbox.Height=123;Put(l,mapbox,13,41);
            if(state!=null&&state.Monitors.Count>0){
                var ms=state.Monitors;int minX=ms.Min(m=>m.Bounds.Left),minY=ms.Min(m=>m.Bounds.Top),maxX=ms.Max(m=>m.Bounds.Right),maxY=ms.Max(m=>m.Bounds.Bottom);
                double scale=Math.Min(374.0/Math.Max(1,maxX-minX),103.0/Math.Max(1,maxY-minY));double dx=(398-(maxX-minX)*scale)/2,dy=(121-(maxY-minY)*scale)/2;
                for(int i=0;i<ms.Count;i++){
                    var m=ms[i];string id;state.Settings.Bindings.TryGetValue(m.Id,out id);
                    double w=Math.Max(12,m.Bounds.Width*scale-4),h=Math.Max(12,m.Bounds.Height*scale-4);
                    Brush accent=DeviceAccent(id);var box=FlatPanel(Theme.Brush(accent==Copper?"#393337":accent==Teal?"#29383B":"#353440"),accent,5);
                    box.Width=w;box.Height=h;box.ToolTip=m.Name+" | "+NameOf(id)+" | "+m.Bounds.Width+" × "+m.Bounds.Height;
                    var labels=new StackPanel{VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(4)};
                    labels.Children.Add(new TextBlock{Text="0"+(i+1)+"  屏幕 "+(i+1),FontSize=w<110?10:12,FontWeight=FontWeights.SemiBold,Foreground=Theme.Text,TextAlignment=TextAlignment.Center,TextTrimming=TextTrimming.CharacterEllipsis});
                    if(h>36)labels.Children.Add(new TextBlock{Text=NameOf(id),Foreground=accent,FontSize=10,TextAlignment=TextAlignment.Center,TextTrimming=TextTrimming.CharacterEllipsis});
                    box.Child=labels;box.MouseLeftButtonUp+=delegate{page=1;BuildPage();};box.Cursor=System.Windows.Input.Cursors.Hand;
                    Put(map,box,dx+(m.Bounds.Left-minX)*scale,dy+(m.Bounds.Top-minY)*scale);
                }
            }else Put(map,Label("正在读取显示器…",12,0,Theme.Muted),12,48);
            var right=Card(424,177,10);var r=new Canvas();right.Content(r);Put(content,right,440,82);Put(r,Label("实际音频路由",14,0,Teal),16,12);
            Put(r,Label("目标 / 实际输出",10,0,Theme.Muted),314,15);
            var routeRows=new StackPanel();var routeScroll=new ScrollViewer{Width=398,Height=126,Content=routeRows};Put(r,routeScroll,13,40);
            if(state==null||state.Apps.Count==0)routeRows.Children.Add(new TextBlock{Text="尚未配置应用规则。\n点击「应用规则」添加正在运行的应用。",Foreground=Theme.Muted,FontSize=12,Margin=new Thickness(6,10,0,0),TextWrapping=TextWrapping.Wrap});
            else foreach(var a in state.Apps){
                var row=new Canvas{Width=382,Height=42};routeRows.Children.Add(row);
                Put(row,AppMark(a.Path,23),4,8);Put(row,Label(a.Name,12,125),34,2);
                var mode=Label("",10,135,Theme.Muted);Put(row,mode,34,21);
                var actual=Label("",11,207,Theme.Text);actual.TextAlignment=TextAlignment.Right;Put(row,actual,171,2);
                var target=Label("",10,207,Teal);target.TextAlignment=TextAlignment.Right;Put(row,target,171,21);
                routeLabels[a.Path]=new[]{mode,actual,target};
                Put(row,new Border{Background=PanelStroke,Height=1,Width=380,Opacity=.6},1,41);
            }
            Put(content,Label("实时混音器",15,0,Copper),0,274);workSummary=Label("",11,450,Theme.Muted);Put(content,workSummary,106,277);
            var filter=new CheckBox{Content="仅显示活动会话",IsChecked=activeOnly,Foreground=Theme.Muted};filter.Click+=delegate{activeOnly=filter.IsChecked==true;BuildPage();};Put(content,filter,704,277);
            var grid=new WrapPanel{Width=856,Orientation=Orientation.Horizontal};mixScroll=new ScrollViewer{Width=864,Height=305,Content=grid,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};Put(content,mixScroll,0,306);
            if(state==null||state.Endpoints.Count==0)grid.Children.Add(Label("当前没有可用输出设备。",13,0,Theme.Muted));
            else{
                var ss=MixerSessions();
                foreach(var e in state.Endpoints.OrderByDescending(e=>e.DefaultMultimedia).ThenByDescending(e=>ss.Count(s=>s.EndpointId==e.Id)).ThenBy(e=>e.Name)){
                    var es=ss.Where(s=>s.EndpointId==e.Id).ToList();Brush accent=DeviceAccent(e.Id);
                    var card=Card(420,117+Math.Max(1,es.Count)*48,10);card.Margin=new Thickness(0,0,8,8);var p=new Canvas();card.Content(p);grid.Children.Add(card);
                    Put(p,Theme.Glyph("audio",20),13,15);
                    Put(p,Label(NameOf(e.Id),13,274,accent),42,9);
                    string role=e.DefaultMultimedia?"默认输出":e.DefaultCommunications?"默认通信":"输出设备";
                    var tag=Label(role,10,76,Theme.Muted);tag.TextAlignment=TextAlignment.Right;Put(p,tag,329,14);
                    Put(p,Label((e.FormatDisplay??"格式未知"),10,340,Theme.Muted),42,31);
                    string id=e.Id;var entry=MakeMixer(p,"e|"+id,"设备音量",null,52,accent,delegate(float? v,bool? m){engine.SetEndpointLevel(id,v,m);},true);mixerWidgets[entry.Key]=entry;
                    Put(p,new Border{Width=392,Height=1,Background=PanelStroke},14,107);
                    if(es.Count==0)Put(p,Label("暂无"+(activeOnly?"活动":"可用")+"音频会话",11,0,Theme.Muted),16,129);
                    for(int j=0;j<es.Count;j++){
                        AudioSession session=es[j];string endpoint=session.EndpointId,instance=session.InstanceId;int pid=session.Pid;
                        var widget=MakeMixer(p,SessionKey(session),session.Name??("PID "+pid),session.Path,112+j*48,accent,delegate(float? v,bool? m){engine.SetSessionLevel(endpoint,instance,pid,v,m);},false);
                        mixerWidgets[widget.Key]=widget;
                    }
                }
            }
            var saved=mixScroll;Dispatcher.BeginInvoke(DispatcherPriority.Loaded,new Action(delegate{if(saved==mixScroll)saved.ScrollToVerticalOffset(mixOffset);}));
            Put(content,Compact("＋ 保存音频预设",SavePresetDialog,132,Copper),0,620);
            if(state!=null){int x=140;foreach(var profile in state.Settings.Profiles.Take(4)){string name=profile.Name;var b=Compact(name,delegate{engine.LoadProfile(name);},108,Teal);b.ToolTip="应用预设："+name;Put(content,b,x,620);x+=115;}}
            var fallback=Label("备用路由："+FallbackLabel(),11,233,Theme.Muted);fallback.TextAlignment=TextAlignment.Right;Put(content,fallback,631,629);
        }
        string FallbackLabel(){return state==null?"保留当前输出":state.Settings.FallbackMode=="device"?NameOf(state.Settings.FallbackEndpoint):state.Settings.FallbackMode=="original"?"恢复原输出":"保留当前输出";}
        MixerWidget MakeMixer(Canvas p,string key,string name,string path,double y,Brush accent,Action<float?,bool?> write,bool master){
            var w=new MixerWidget{Key=key,Write=write};
            if(!master){Put(p,AppMark(path,20),15,y+6);Put(p,Label(name,11,120),42,y+5);}else Put(p,Label(name,11,75,Theme.Muted),14,y+4);
            w.Slider=new Slider{Minimum=0,Maximum=100,SmallChange=1,LargeChange=5,Width=master?229:167,Height=24,Foreground=accent,IsEnabled=false,ToolTip=name+"音量"};
            Put(p,w.Slider,master?90:152,y);
            w.Value=Label("—",11,42);w.Value.TextAlignment=TextAlignment.Right;Put(p,w.Value,324,y+4);
            w.Mute=Compact("静音",delegate{if(!w.Available)return;w.IgnoreUntil=Native.Milliseconds+1100;w.Muted=!w.Muted;w.Mute.Content=w.Muted?"取消":"静音";w.Write(null,w.Muted);},42);w.Mute.Height=24;w.Mute.FontSize=9;w.Mute.Padding=new Thickness(2);w.Mute.IsEnabled=false;Put(p,w.Mute,369,y);
            w.Meter=new ProgressBar{Width=master?397:257,Height=4,Minimum=0,Maximum=100,Foreground=Teal,Background=Theme.Brush("#42434B"),BorderThickness=new Thickness(0)};Put(p,w.Meter,master?13:152,y+29);
            var timer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(85)};
            timer.Tick+=delegate{timer.Stop();w.Write((float)(w.Slider.Value/100),null);};
            w.Slider.ValueChanged+=delegate{if(mixUpdating||building||!w.Available)return;w.Value.Text=Math.Round(w.Slider.Value)+"%";w.IgnoreUntil=Native.Milliseconds+1000;timer.Stop();timer.Start();};
            return w;
        }
        void UpdateMixer(MixerWidget w,bool available,bool muted,float volume,bool meter,float peak){
            w.Available=available;w.Slider.IsEnabled=w.Mute.IsEnabled=available;w.Meter.Value=meter?100*peak:0;w.Meter.Opacity=meter?1:.25;
            if(Native.Milliseconds<w.IgnoreUntil||w.Slider.IsMouseCaptureWithin)return;
            w.Muted=muted;w.Slider.Value=volume*100;w.Value.Text=available?Math.Round(volume*100)+"%":"—";w.Mute.Content=muted?"取消":"静音";w.Mute.Foreground=muted?Amber:Theme.Muted;
        }
        void WorkbenchLive(){
            if(state==null)return;
            if(trayState!=null)trayState.Pause.Text=state.Paused?"继续跟随":"暂停跟随（保留当前输出）";
            if(pauseAction!=null)pauseAction.Content=state.Paused?"继续跟随":"暂停跟随";
            if(workSummary!=null)workSummary.Text=state.Endpoints.Count+" 个输出设备 · "+state.Sessions.Count(s=>s.State==1)+" 个活动会话"+(!string.IsNullOrEmpty(state.FocusPath)?" · 聚焦中":" · 独立控制");
            foreach(var a in state.Apps){
                TextBlock[] labels;
                string mode=a.TemporaryEndpoint!=null?"临时接管":!a.Enabled?"Windows 管理":a.Mode=="fixed"?"固定输出":a.Monitor+" · 自动跟随";
                string actual=a.ActualEndpoints.Length==0?"暂无活动会话":string.Join(" / ",a.ActualEndpoints.Select(NameOf));
                string target=string.IsNullOrEmpty(a.RequestedEndpoint)?"无请求":"目标："+NameOf(a.RequestedEndpoint);
                if(routeLabels.TryGetValue(a.Path,out labels)){labels[0].Text=mode;labels[1].Text=actual;labels[1].ToolTip=actual;labels[2].Text=target;labels[2].ToolTip=a.Status+" | "+target;labels[2].Foreground=a.ActualEndpoints.Length>0&&a.ActualEndpoints.Contains(a.TargetEndpoint)?Green:Amber;}
                if(ruleLabels.TryGetValue(a.Path,out labels)){labels[0].Text=a.WindowTitle;labels[1].Text="实际："+actual;labels[2].Text=target+"  ·  "+a.Status;}
            }
            mixUpdating=true;try{
                foreach(var l in state.Levels){MixerWidget w;if(mixerWidgets.TryGetValue("e|"+l.Id,out w))UpdateMixer(w,l.VolumeAvailable,l.Muted,l.Volume,l.MeterAvailable,l.Peak);}
                foreach(var s in state.Sessions){MixerWidget w;if(mixerWidgets.TryGetValue(SessionKey(s),out w))UpdateMixer(w,s.VolumeAvailable,s.Muted,s.Volume,s.MeterAvailable,s.Peak);}
            }finally{mixUpdating=false;}
        }
        ComboBox OutputCombo(string id,double width,string empty){
            var c=new ComboBox{Width=width,Height=33};if(empty!=null)c.Items.Add(new Endpoint{Id="",Name=empty});
            if(state!=null)foreach(var e in state.Endpoints)c.Items.Add(new Endpoint{Id=e.Id,Name=NameOf(e.Id)});
            var selected=c.Items.Cast<Endpoint>().FirstOrDefault(e=>e.Id==id);
            if(selected==null&&!string.IsNullOrEmpty(id)){selected=new Endpoint{Id=id,Name="离线设备 · 保留配置"};c.Items.Add(selected);}
            c.SelectedItem=selected??(c.Items.Count==0?null:c.Items[0]);return c;
        }
        string SelectedOutput(ComboBox c){var e=c.SelectedItem as Endpoint;return e==null?null:e.Id;}
        void DeviceWorkspace(){
            previousMonitor=Compact("‹",delegate{if(monitorScroller!=null)monitorScroller.ScrollToHorizontalOffset(monitorScroller.HorizontalOffset-440);},36);nextMonitor=Compact("›",delegate{if(monitorScroller!=null)monitorScroller.ScrollToHorizontalOffset(monitorScroller.HorizontalOffset+440);},36);Put(content,previousMonitor,666,10);Put(content,nextMonitor,710,10);Put(content,Compact("识别屏幕",Identify,106,Teal),758,10);
            BuildMonitorCards(87,166);
            var fallbackCard=Card(864,72,10);var p=new Canvas();fallbackCard.Content(p);Put(content,fallbackCard,0,258);
            Put(p,Label("设备离线时",13,165,Copper),16,11);Put(p,Label("目标不可用时如何处理",10,190,Theme.Muted),16,38);
            var mode=new ComboBox{Width=172,Height=33};foreach(string s in new[]{"保留当前输出","恢复原输出","切换至备用设备"})mode.Items.Add(s);
            mode.SelectedIndex=state==null?0:state.Settings.FallbackMode=="original"?1:state.Settings.FallbackMode=="device"?2:0;
            var fallback=OutputCombo(state==null?null:state.Settings.FallbackEndpoint,350,"选择备用设备");fallback.IsEnabled=mode.SelectedIndex==2;
            Action save=delegate{if(building)return;fallback.IsEnabled=mode.SelectedIndex==2;string output=SelectedOutput(fallback);if(mode.SelectedIndex==2&&string.IsNullOrEmpty(output))return;engine.SetFallback(new[]{"keep","original","device"}[Math.Max(0,mode.SelectedIndex)],output);};
            mode.SelectionChanged+=delegate{save();};fallback.SelectionChanged+=delegate{save();};Put(p,mode,200,19);Put(p,fallback,393,19);
            Put(content,Label("可用音频输出  ·  点击试听辨认设备",14,0,Teal),0,344);
            var rows=new StackPanel();var scroll=new ScrollViewer{Width=864,Height=269,Content=rows};Put(content,scroll,0,375);
            if(state!=null)foreach(var e in state.Endpoints){
                string id=e.Id;var card=Card(844,65,10);card.Margin=new Thickness(0,0,0,7);rows.Children.Add(card);var r=new Canvas();card.Content(r);
                Put(r,Theme.Glyph("audio",20),15,20);Put(r,Label(e.Name,12,540),48,8);Put(r,Label((e.FormatDisplay??"格式未知")+(e.DefaultMultimedia?"   · 默认输出":e.DefaultCommunications?"   · 默认通信":""),10,390,Teal),48,35);
                var feedback=Label("",10,190,Theme.Muted);feedback.TextAlignment=TextAlignment.Right;Put(r,feedback,523,25);testLabels[id]=feedback;
                var play=Compact("▶ 试听",delegate{ToggleDeviceTest(id);},110,Teal);play.ToolTip="使用此设备播放短提示音；不更改默认设备、音量或静音状态";Put(r,play,715,16);testButtons[id]=play;RefreshTestControls();
            }
        }
        void RuleWorkspace(){
            Put(content,Compact("＋ 添加正在运行的应用",ShowAdd,192,Copper),672,10);
            var rows=new StackPanel();appScroller=new ScrollViewer{Width=864,Height=562,Content=rows};Put(content,appScroller,0,86);
            var sc=appScroller;Dispatcher.BeginInvoke(DispatcherPriority.Loaded,new Action(delegate{if(sc==appScroller)sc.ScrollToVerticalOffset(appScrollOffset);}));
            if(state==null||state.Apps.Count==0){rows.Children.Add(Label("还没有应用规则。添加正在运行的应用后，可以设置跟随、固定或 Windows 管理。",12,0,Theme.Muted));return;}
            foreach(var a in state.Apps){
                string path=a.Path;var c=Card(844,150,10);c.Margin=new Thickness(0,0,0,8);rows.Children.Add(c);var p=new Canvas();c.Content(p);
                Put(p,AppMark(path,26),15,12);Put(p,Label(a.Name,15,290,Copper),53,9);
                var window=Label(a.WindowTitle,10,355,Theme.Muted);Put(p,window,53,36);
                var actual=Label("",12,808,Teal);Put(p,actual,16,105);var target=Label("",10,808,Theme.Muted);Put(p,target,16,128);ruleLabels[path]=new[]{window,actual,target};
                var mode=new ComboBox{Width=135,Height=33};foreach(var m in new[]{"跟随屏幕","固定输出","Windows 管理"})mode.Items.Add(m);mode.SelectedIndex=!a.Enabled?2:a.Mode=="fixed"?1:0;
                var fixedOut=OutputCombo(a.FixedEndpoint,250,"选择固定输出");fixedOut.IsEnabled=mode.SelectedIndex==1;
                Action set=delegate{if(building)return;fixedOut.IsEnabled=mode.SelectedIndex==1;string id=SelectedOutput(fixedOut);if(mode.SelectedIndex==1&&string.IsNullOrEmpty(id))return;engine.SetRouteMode(path,new[]{"follow","fixed","windows"}[Math.Max(0,mode.SelectedIndex)],id);};
                mode.SelectionChanged+=delegate{set();};fixedOut.SelectionChanged+=delegate{if(mode.SelectedIndex==1)set();};
                Put(p,mode,16,64);Put(p,fixedOut,159,64);
                var temp=OutputCombo(a.TemporaryEndpoint,207,"临时输出（无）");temp.IsEnabled=a.Enabled;temp.Foreground=Violet;temp.ToolTip="临时接管，不写入永久规则；选择无可恢复原规则";temp.SelectionChanged+=delegate{if(!building)engine.SetTemporaryOutput(path,SelectedOutput(temp));};Put(p,temp,424,64);
                var voice=new CheckBox{Content="通话播放也跟随",IsChecked=a.Communications,IsEnabled=a.Enabled};voice.Click+=delegate{engine.Rule(path,a.Enabled,voice.IsChecked==true);};Put(p,voice,635,74);
                Put(p,IconButton("close","移除规则并恢复原输出",delegate{engine.Remove(path);}),795,10);
            }
        }
        void SavePresetDialog(){
            var veil=new Border{Width=1120,Height=760,Background=Theme.Brush("#B014171B")};var card=Card(420,214,12);var p=new Canvas();card.Content(p);veil.Child=card;card.HorizontalAlignment=HorizontalAlignment.Center;card.VerticalAlignment=VerticalAlignment.Center;surface.Children.Add(veil);
            Action close=delegate{surface.Children.Remove(veil);cards.Remove(card);};
            Put(p,Label("保存音频预设",20,0,Copper),22,18);Put(p,Label("保存当前屏幕绑定、应用规则和备用输出，不更改音量。",11,375,Theme.Muted),22,56);
            var name=new TextBox{Width=376,Height=36,Background=Theme.Brush("#26272B"),Foreground=Theme.Text,BorderBrush=PanelStroke,Padding=new Thickness(8),FontSize=13};Put(p,name,22,89);
            Put(p,Compact("取消",close,92),205,159);Put(p,Compact("保存",delegate{if(string.IsNullOrWhiteSpace(name.Text))return;engine.SaveProfile(name.Text);close();},92,Copper),306,159);name.Focus();
        }
        void PresetsWorkspace(){
            Put(content,Compact("＋ 保存当前设置",SavePresetDialog,150,Copper),714,10);
            var list=new StackPanel();var scroll=new ScrollViewer{Width=864,Height=552,Content=list};Put(content,scroll,0,86);
            if(state==null||state.Settings.Profiles.Count==0){list.Children.Add(Label("暂无预设。先配置屏幕与应用，再保存为工作、游戏或夜间方案。",12,0,Theme.Muted));return;}
            foreach(var profile in state.Settings.Profiles){string n=profile.Name;var c=Card(844,84,10);c.Margin=new Thickness(0,0,0,9);list.Children.Add(c);var p=new Canvas();c.Content(p);
                Put(p,Label(n,16,455,Copper),18,12);Put(p,Label(profile.Bindings.Count+" 个屏幕绑定 · "+profile.Rules.Count+" 条应用规则 · "+profile.DelayMs+" ms 防抖",11,490,Theme.Muted),18,48);
                Put(p,Compact("应用",delegate{engine.LoadProfile(n);},110,Teal),594,26);Put(p,Compact("删除",delegate{if(MessageBox.Show(this,"删除预设「"+n+"」？当前音频规则不会改变。","删除预设",MessageBoxButton.YesNo,MessageBoxImage.Question)==MessageBoxResult.Yes)engine.DeleteProfile(n);},104),720,26);
            }
        }
        void SettingsWorkspace(){
            var scale=new ComboBox{Width=236};double[] scales={.75,.85,1,1.15,1.3,1.5};foreach(double s in scales)scale.Items.Add((s*100)+"%");scale.SelectedIndex=Array.FindIndex(scales,s=>Math.Abs(s-currentScale)<.02);scale.SelectionChanged+=delegate{if(!building&&scale.SelectedIndex>=0)ApplyScale(scales[scale.SelectedIndex],true);};SettingRow(80,"screen","界面比例","按屏幕可用空间缩放。",scale);
            var delay=new ComboBox{Width=236};int[] choices={40,80,120,200,350,500};foreach(int d in choices)delay.Items.Add(d+" ms");delay.SelectedIndex=state==null?2:Math.Max(0,Array.IndexOf(choices,state.Settings.DelayMs));delay.SelectionChanged+=delegate{if(!building&&delay.SelectedIndex>=0)engine.SetDelay(choices[delay.SelectedIndex]);};SettingRow(171,"sliders","跨屏防抖","设置切换前的稳定等待时间。",delay);
            var startup=new CheckBox{Content="开启",IsChecked=startupEnabled,IsEnabled=!preview};startup.Click+=delegate{try{new StartupRegistration().SetEnabled(startup.IsChecked==true);startupEnabled=startup.IsChecked==true;}catch(Exception ex){startup.IsChecked=startupEnabled;MessageBox.Show(this,ex.Message);}};SettingRow(262,"play","开机自启动","沿用上次保存的规则。",startup);
            var background=new CheckBox{Content="开启",IsChecked=keepRunningOnClose};background.Click+=delegate{keepRunningOnClose=background.IsChecked==true;engine.SetCloseBehavior(keepRunningOnClose);};SettingRow(353,"screen","关闭后后台运行","关闭窗口后继续在托盘跟随。",background);
        }
        readonly Dictionary<string,Button> testButtons=new Dictionary<string,Button>();
        readonly Dictionary<string,TextBlock> testLabels=new Dictionary<string,TextBlock>();
        CancellationTokenSource deviceTestCancel;string testDeviceId,finishedTestId,testResult;
        void RefreshTestControls(){
            foreach(var pair in testButtons){bool current=testDeviceId==pair.Key;pair.Value.IsEnabled=deviceTestCancel==null||current;pair.Value.Content=current?"■ 停止":"▶ 试听";pair.Value.Foreground=current?Copper:Teal;}
            foreach(var pair in testLabels){pair.Value.Text=pair.Key==testDeviceId?"正在播放提示音…":pair.Key==finishedTestId?(testResult??""):"";pair.Value.ToolTip=pair.Value.Text;}
        }
        void CancelDeviceTest(){if(deviceTestCancel!=null)deviceTestCancel.Cancel();}
        void ToggleDeviceTest(string endpoint){
            if(deviceTestCancel!=null){if(endpoint==testDeviceId)CancelDeviceTest();return;}
            if(state==null||!state.Endpoints.Any(e=>e.Id==endpoint))return;
            var c=new CancellationTokenSource();deviceTestCancel=c;testDeviceId=endpoint;finishedTestId=null;testResult=null;RefreshTestControls();
            var worker=new Thread(delegate(){
                string result;try{Audio.PlayDeviceTest(endpoint,false,c.Token);result=c.IsCancellationRequested?"已停止":"试听完成";}
                catch(Exception ex){result="试听失败："+ex.Message;}
                if(!Dispatcher.HasShutdownStarted)Dispatcher.BeginInvoke(new Action(delegate{
                    if(deviceTestCancel!=c){c.Dispose();return;}deviceTestCancel=null;testDeviceId=null;finishedTestId=endpoint;testResult=result;c.Dispose();RefreshTestControls();
                }));else c.Dispose();
            }){IsBackground=true,Name="ScreenEcho device test"};worker.SetApartmentState(ApartmentState.MTA);worker.Start();
        }
        void InstallTrayActions(System.Windows.Forms.ContextMenuStrip menu){
            trayState=new FormsMenuState();trayState.Pause=new System.Windows.Forms.ToolStripMenuItem("暂停跟随（保留当前输出）",null,delegate{Dispatcher.BeginInvoke(new Action(delegate{if(state!=null)engine.PauseAutomation(!state.Paused);}));});menu.Items.Add(trayState.Pause);
            menu.Items.Add("恢复原输出",null,delegate{Dispatcher.BeginInvoke(new Action(engine.RestoreAllOutputs));});
        }
    }
}
