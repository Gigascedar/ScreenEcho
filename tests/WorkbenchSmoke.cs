using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using ScreenEcho;
using Forms=System.Windows.Forms;
class WorkbenchSmoke{
    static T Field<T>(Shell shell,string name){return (T)typeof(Shell).GetField(name,BindingFlags.NonPublic|BindingFlags.Instance).GetValue(shell);}
    static void Set(Shell s,string n,object v){typeof(Shell).GetField(n,BindingFlags.NonPublic|BindingFlags.Instance).SetValue(s,v);}
    static void Call(Shell s,string m){typeof(Shell).GetMethod(m,BindingFlags.NonPublic|BindingFlags.Instance).Invoke(s,null);}
    static void Check(bool v,string n){if(!v)throw new Exception(n);Console.WriteLine("PASS: "+n);}
    static IEnumerable<T> Desc<T>(DependencyObject root) where T:DependencyObject{for(int i=0;i<VisualTreeHelper.GetChildrenCount(root);i++){var c=VisualTreeHelper.GetChild(root,i);if(c is T)yield return (T)c;foreach(var x in Desc<T>(c))yield return x;}}
    static void Render(Shell s,string f){var root=(FrameworkElement)s.Content;root.Measure(new Size(1140,780));root.Arrange(new Rect(0,0,1140,780));root.UpdateLayout();var bitmap=new RenderTargetBitmap(1140,780,96,96,PixelFormats.Pbgra32);bitmap.Render(root);var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(bitmap));using(var fs=File.Create(f))png.Save(fs);}
    static double Luminance(string hex){var c=(Color)ColorConverter.ConvertFromString(hex);Func<byte,double> linear=v=>v/255.0<=.04045?v/255.0/12.92:Math.Pow((v/255.0+.055)/1.055,2.4);return .2126*linear(c.R)+.7152*linear(c.G)+.0722*linear(c.B);}
    static double Contrast(string a,string b){double x=Luminance(a),y=Luminance(b);return (Math.Max(x,y)+.05)/(Math.Min(x,y)+.05);}
    static AudioSession Session(string id,int pid,string n,float volume,float peak){return new AudioSession{Pid=pid,EndpointId=id,Name=n,Path=Path.Combine(Environment.SystemDirectory,"notepad.exe"),InstanceId=pid.ToString(),State=1,VolumeAvailable=true,MeterAvailable=true,Volume=volume,Peak=peak};}
    [STAThread] static int Main(string[] args){
        Store.Write("settings.json",new Settings());Store.Write("recovery.json",new List<Recovery>());var app=new System.Windows.Application();var shell=new Shell(true);
        try{
            var conf=new Settings{Style=VisualTheme.Studio,AppearanceRevision=1};
            conf.Bindings["left"]="dac";conf.Bindings["right"]="hdmi";conf.Profiles.Add(new AudioProfile{Name="工作模式"});conf.Profiles.Add(new AudioProfile{Name="夜间模式"});
            var e=new List<Endpoint>{new Endpoint{Id="dac",Name="TOPPING DX5 II",FormatDisplay="48 kHz / 24 bit / 2 声道",DefaultMultimedia=true},new Endpoint{Id="hdmi",Name="HDMI 显示器",FormatDisplay="48 kHz / 16 bit / 2 声道"},new Endpoint{Id="headset",Name="SteelSeries Nova 5",FormatDisplay="48 kHz / 24 bit / 2 声道",DefaultCommunications=true}};
            var ss=new List<AudioSession>{Session("dac",1,"游戏",.78f,.4f),Session("dac",2,"Spotify",.33f,.21f),Session("hdmi",3,"Chrome",.45f,.27f),Session("hdmi",4,"VLC",.58f,.13f),Session("headset",5,"Discord",.55f,.17f)};
            var a=new List<AppState>{new AppState{Path="C:\\test\\game.exe",Name="游戏",Enabled=true,Mode="fixed",FixedEndpoint="dac",ActualEndpoints=new[]{"dac"},RequestedEndpoint="dac",TargetEndpoint="dac",Status="已验证活动音频会话",Monitor="屏幕 1"},new AppState{Path="C:\\test\\chrome.exe",Name="Chrome",Enabled=true,Mode="follow",ActualEndpoints=new[]{"hdmi"},RequestedEndpoint="hdmi",TargetEndpoint="hdmi",Status="已验证活动音频会话",Monitor="屏幕 2"},new AppState{Path="C:\\test\\discord.exe",Name="Discord",Enabled=true,Mode="fixed",FixedEndpoint="headset",ActualEndpoints=new[]{"headset"},TargetEndpoint="headset",RequestedEndpoint="headset",Status="已验证活动音频会话"}};
            var snap=new EngineState{Settings=conf,Running=true,Monitors=new List<MonitorInfo>{new MonitorInfo{Id="left",Name="主显示器",Bounds=new System.Drawing.Rectangle(0,0,2560,1440)},new MonitorInfo{Id="right",Name="副显示器",Bounds=new System.Drawing.Rectangle(2560,0,1920,1080)}},Endpoints=e,Apps=a,Windows=new List<WindowInfo>(),Log=new[]{"17:28:55  Chrome 已迁移至屏幕 2"},Sessions=ss,Levels=new List<EndpointLevel>{new EndpointLevel{Id="dac",Volume=.64f,Peak=.45f,VolumeAvailable=true,MeterAvailable=true},new EndpointLevel{Id="hdmi",Volume=.42f,Peak=.22f,VolumeAvailable=true,MeterAvailable=true},new EndpointLevel{Id="headset",Volume=.53f,Peak=.1f,VolumeAvailable=true,MeterAvailable=true}}};
            Set(shell,"state",snap);Call(shell,"BuildPage");Render(shell,args[0]);
            var content=Field<Canvas>(shell,"content");var sliders=Desc<Slider>(content).ToList();
            Check(Field<string>(shell,"visualStyle")==VisualTheme.Studio,"Studio is default visual mode");
            Check(sliders.Count==8,"Three devices and five sessions are independently controllable");
            Check(sliders.Any(x=>Math.Abs(x.Value-78)<.1)&&sliders.Any(x=>Math.Abs(x.Value-64)<.1),"Live volume values match snapshot");
            Check(sliders.Select(x=>x.Foreground.ToString()).Distinct().Count()==3,"Copper, teal and violet are distinct slider accents");
            var initial=sliders[0];snap.Levels[0].Volume=.49f;Call(shell,"UpdateLive");
            Check(Desc<Slider>(content).Contains(initial)&&sliders.Any(x=>Math.Abs(x.Value-49)<.1),"Live updates reuse controls instead of rebuilding");
            var root=Path.GetDirectoryName(args[0]);
            for(int i=1;i<=6;i++){Set(shell,"page",i);Call(shell,"BuildPage");Render(shell,Path.Combine(root,"page-"+i+".png"));
                if(i==1)Check(Desc<ComboBox>(content).Count()>=4&&Desc<TextBox>(content).Count()==0&&Desc<Button>(content).Count(b=>object.Equals(b.Content,"▶ 试听"))==3,"Monitor bindings, fallback and one test button per device; aliases removed");
                if(i==2)Check(Desc<ComboBox>(content).Count()>=9,"Rule modes, fixed endpoints and temporary targets rendered");
                if(i==3)Check(Desc<Button>(content).Count()>=5,"Profile save, apply and delete controls rendered");
                if(i==4)Check(Desc<ComboBox>(content).Count()==2&&!Desc<TextBlock>(content).Any(t=>t.Text.Contains("界面风格")||t.Text.Contains("旧版外观")),"Settings retain only scaling and delay selectors; appearance removed");
                if(i==5)Check(Desc<TextBox>(content).Any(),"Diagnostics log rendered");if(i==6)Check(Desc<Button>(content).Any(b=>object.Equals(b.Content,"开始聚焦"))&&Desc<ComboBox>(content).Count()>=5,"Focus selection and individual volume caps rendered");
            }
            Check(Field<List<Button>>(shell,"nav").Count==7,"Seven navigation destinations available");var side=Field<Canvas>(shell,"side");Check(!Desc<Button>(side).Any(b=>b.ToolTip!=null&&b.ToolTip.ToString().Contains("折叠"))&&!Desc<TextBlock>(side).Any(t=>t.Text.Contains("设置与功能")||t.Text.Contains("暮色暖灰")),"Fixed sidebar without old heading or collapse control");Check(Desc<TextBlock>(side).Any(t=>t.Text=="预设风格")&&PalettePreset.All.Length==4,"Four palette presets shown in fixed sidebar");
            Set(shell,"page",0);Call(shell,"BuildPage");Render(shell,Path.Combine(root,"palette-before.png"));
            var paletteButtons=Field<Dictionary<string,Button>>(shell,"paletteButtons");Check(paletteButtons.Count==4&&paletteButtons.Values.All(b=>b.Content is Canvas&&((Canvas)b.Content).Children.Count==2&&((Canvas)b.Content).Children.Cast<UIElement>().All(c=>c is Border)&&b.ToolTip!=null)&&paletteButtons.Values.Select(b=>Canvas.GetTop(b)).Distinct().Count()==1,"Four text-free dual-color buttons in one horizontal row");var originalSlider=Desc<Slider>(content).First();
            var knownColors=new HashSet<string>();
            foreach(var preset in PalettePreset.All){
                var beforeSlider=Desc<Slider>(content).First();double volume=beforeSlider.Value;
                paletteButtons[preset.Id].RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                Check(Field<string>(shell,"activePalette")==preset.Id&&snap.Settings.Palette==preset.Id,"Palette click selects "+preset.Id);
                Check(object.ReferenceEquals(originalSlider,Desc<Slider>(content).First())&&Math.Abs(beforeSlider.Value-volume)<.001,"Palette change preserves live mixer control and value "+preset.Id);
                string actual=((SolidColorBrush)Field<Canvas>(shell,"surface").Background).Color.ToString();
                Check(actual=="#FF"+preset.ColorFor("#1E2025").Substring(1)&&knownColors.Add(actual),"Distinct palette surface "+preset.Id);
                Check(Contrast(preset.ColorFor("#F1EDE8"),preset.ColorFor("#292B32"))>=4.5&&Contrast(preset.ColorFor("#D6B691"),preset.ColorFor("#292B32"))>=4.5&&Contrast(preset.ColorFor("#92BDB7"),preset.ColorFor("#292B32"))>=4.5,"Text and accents have readable contrast "+preset.Id);
                Render(shell,Path.Combine(root,"palette-"+preset.Id+".png"));
            }
            paletteButtons["klein"].RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            bool persisted=false;for(int i=0;i<100;i++){System.Threading.Thread.Sleep(25);try{if(Store.Read("settings.json",new Settings()).Palette=="klein"){persisted=true;break;}}catch(IOException){}}
            Check(persisted,"Palette selection is persisted locally");
            paletteButtons["champagne"].RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            Check(PalettePreset.Normalize("unknown")=="champagne","Unknown palette falls back safely");
            Console.WriteLine("WORKBENCH UI SMOKE PASS");return 0;
        }catch(Exception ex){Console.WriteLine(ex);return 1;}finally{Field<RoutingEngine>(shell,"engine").Dispose();var tray=Field<Forms.NotifyIcon>(shell,"tray");tray.Visible=false;tray.Dispose();}
    }
}