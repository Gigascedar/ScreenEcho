using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Forms=System.Windows.Forms;

namespace ScreenEcho {
    public sealed partial class Shell:Window {
        readonly Canvas surface=new Canvas{Name="DesignSurface",Width=1120,Height=760};readonly Canvas content=new Canvas{Width=864,Height=654};readonly Canvas side=new Canvas();
        readonly BitmapSource brand=Theme.Art("Brand.png");readonly List<GlassCard> cards=new List<GlassCard>();
        readonly Dictionary<string,ImageSource> appIcons=new Dictionary<string,ImageSource>(StringComparer.OrdinalIgnoreCase);
        readonly RoutingEngine engine;readonly Forms.NotifyIcon tray=new Forms.NotifyIcon();readonly bool preview;
        readonly List<Button> nav=new List<Button>();readonly Dictionary<string,Button> paletteButtons=new Dictionary<string,Button>();string activePalette;readonly GlassCard sidebar,statusCard;readonly Button closeButton;readonly TextBlock modeLabel,toast;
        readonly Border titleLegibility=new Border{Width=1120,Height=58,CornerRadius=new CornerRadius(14)};
        readonly Border pageLegibility=new Border{Width=864,Height=73,CornerRadius=new CornerRadius(14)};
        ScrollViewer monitorScroller;Button previousMonitor,nextMonitor;
        ScrollViewer appScroller;double appScrollOffset;
        readonly Dictionary<string,CheckBox[]> rowSwitches=new Dictionary<string,CheckBox[]>();
        string visualStyle,colorHex;Color visualColor;bool visualMotion,startupEnabled,keepRunningOnClose;string appliedStyle,appliedColor;bool appliedMotion;
        EngineState state,pendingState;readonly object updateGate=new object();bool updateQueued;int page;string structure="";bool exiting,closed,quitRequested,scaleSet,building,fitToScreen;double currentScale=1;
        System.Drawing.Rectangle restoreBounds;
        readonly Dictionary<string,TextBlock[]> rowText=new Dictionary<string,TextBlock[]>();TextBlock metricScreens,metricDevices,metricDelay;TextBox logText;TextBlock[] overviewValues;
        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr hwnd,int attribute,ref int value,int size);
        [StructLayout(LayoutKind.Sequential)] struct GlassMargins { public int Left,Right,Top,Bottom; }
        [DllImport("dwmapi.dll")] static extern int DwmExtendFrameIntoClientArea(IntPtr hwnd,ref GlassMargins margins);
        [StructLayout(LayoutKind.Sequential)] struct AccentPolicy { public int State,Flags,GradientColor,AnimationId; }
        [StructLayout(LayoutKind.Sequential)] struct WindowCompositionAttributeData { public int Attribute;public IntPtr Data;public int Size; }
        [DllImport("user32.dll",SetLastError=true)] static extern bool SetWindowCompositionAttribute(IntPtr hwnd,ref WindowCompositionAttributeData data);
        [StructLayout(LayoutKind.Sequential)] struct NativeRect {public int Left,Top,Right,Bottom;}
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr hwnd,out NativeRect bounds);
        [DllImport("user32.dll",SetLastError=true)] static extern bool SetWindowPos(IntPtr hwnd,IntPtr after,int x,int y,int width,int height,uint flags);
        public Shell(bool isolated){preview=isolated;Title="ScreenEcho · 声随屏动 1.0.3"+(preview?" · 预览":"");Width=1140;Height=780;WindowStyle=WindowStyle.None;ResizeMode=ResizeMode.CanMinimize;WindowStartupLocation=WindowStartupLocation.CenterScreen;Background=Brushes.Transparent;FontFamily=new FontFamily("Microsoft YaHei UI");Foreground=Theme.Text;Icon=brand;
            using(var s=Assembly.GetExecutingAssembly().GetManifestResourceStream("Theme.xaml"))Resources.MergedDictionaries.Add((ResourceDictionary)XamlReader.Load(s));
            var initial=Store.Read("settings.json",new Settings());activePalette=PalettePreset.Normalize(initial.Palette);Theme.ApplyPalette(activePalette);visualStyle=VisualTheme.Studio;visualColor=VisualTheme.ParseColor("#1C2229");colorHex=VisualTheme.ColorHex(visualColor);visualMotion=false;keepRunningOnClose=initial.KeepRunningOnClose;startupEnabled=!preview&&new StartupRegistration().IsEnabled();
            Background=Brushes.Transparent;
            // DWM owns the acrylic surface and the outer rounded edge. An extra
            // WPF border would duplicate the arc at every corner.
            surface.Background=visualStyle==VisualTheme.Studio?Theme.Brush("#1E2025"):Brushes.Transparent;var shell=new Canvas{Width=1140,Height=780,Background=Brushes.Transparent};Put(shell,surface,10,10);var box=new Viewbox{Stretch=Stretch.Uniform,Child=shell};Content=box;
            Put(surface,titleLegibility,0,0);
            surface.PreviewMouseLeftButtonDown+=OnTitlePointerDown;
            Put(surface,new Image{Source=brand,Width=34,Height=34},14,11);var wordmark=Theme.Label("ScreenEcho",19);wordmark.FontFamily=new FontFamily("Segoe UI Semibold");wordmark.FontWeight=FontWeights.SemiBold;wordmark.Width=245;wordmark.ToolTip="ScreenEcho";Put(surface,wordmark,56,8);Put(surface,Theme.Label("声随屏动  /  1.0.3",9,Theme.Muted),57,32);
            statusCard=Card(640,48,12);var statusCanvas=new Canvas();statusCard.Content(statusCanvas);Put(surface,statusCard,324,5);
            modeLabel=Theme.Label("●  准备就绪",12,Theme.Muted);Put(statusCanvas,modeLabel,16,5);toast=Theme.Label("正在读取显示器和设备…",9,Theme.Muted);toast.Width=565;Put(statusCanvas,toast,16,27);
            Put(statusCanvas,IconButton("refresh","刷新显示器、音频设备和应用",delegate{engine.Refresh();}),594,6);
            Put(surface,IconButton("minus","最小化到托盘",delegate{WindowState=WindowState.Minimized;}),990,10);Put(surface,IconButton("maximize","铺满当前屏幕工作区 / 还原",ToggleFit),1030,10);closeButton=IconButton("close",keepRunningOnClose?"隐藏到托盘，继续跟随":"退出并恢复原输出",delegate{Close();});Put(surface,closeButton,1070,10);
            sidebar=Card(210,674,10);sidebar.Content(side);Put(surface,sidebar,14,72);
            string[] names={"音频工作台","屏幕与设备","应用规则","音频预设","设置","诊断与恢复","聚焦与限音"};string[] icons={"sliders","screen","apps","log","gear","restore","audio"};
            Put(side,Theme.Label("音频控制",11,Theme.Muted),20,15);
            for(int i=0;i<names.Length;i++){int index=i;var b=NavButton(icons[i],names[i],delegate{page=index;BuildPage();});nav.Add(b);Put(side,b,8,i<4?32+i*45:i==6?212:282+(i-4)*45);}
            Put(side,Theme.Label("系统",11,Theme.Muted),20,263);
            Put(side,new Border{Width=176,Height=1,Background=Theme.Brush("#45454D")},17,548);
            Put(side,Theme.Label("预设风格",12,Theme.Muted),20,561);
            for(int i=0;i<PalettePreset.All.Length;i++){
                var preset=PalettePreset.All[i];string id=preset.Id;var row=new Canvas{Width=34,Height=17};
                var a=new Border{Width=17,Height=17,CornerRadius=new CornerRadius(3,0,0,3),Background=Theme.RawBrush(preset.SwatchA)};
                var b=new Border{Width=17,Height=17,CornerRadius=new CornerRadius(0,3,3,0),Background=Theme.RawBrush(preset.SwatchB)};
                Put(row,a,0,0);Put(row,b,17,0);
                var button=Button("",delegate{SelectPalette(id);},42);button.Height=27;button.Padding=new Thickness(2);button.Content=row;button.ToolTip=preset.Name;button.Tag=id;System.Windows.Automation.AutomationProperties.SetName(button,preset.Name);
                paletteButtons[id]=button;Put(side,button,15+i*46,587);
            }
            Put(side,Theme.Label("本地运行 · 无虚拟声卡",10,Theme.Muted),19,630);
            RefreshPaletteButtons();
            Put(surface,content,240,82);
            engine=new RoutingEngine();engine.Changed+=OnEngineState;
            using(var icon=Assembly.GetExecutingAssembly().GetManifestResourceStream("Brand.ico"))tray.Icon=new System.Drawing.Icon(icon);
            tray.Visible=true;tray.Text="ScreenEcho · 启动中";var menu=new Forms.ContextMenuStrip();menu.Items.Add("打开 ScreenEcho",null,delegate{Dispatcher.BeginInvoke(new Action(ShowWindow));});InstallTrayActions(menu);menu.Items.Add("退出并恢复输出",null,delegate{Dispatcher.BeginInvoke(new Action(RequestExit));});tray.ContextMenuStrip=menu;tray.DoubleClick+=delegate{Dispatcher.BeginInvoke(new Action(ShowWindow));};
            StateChanged+=delegate{if(WindowState==WindowState.Minimized)Hide();};IsVisibleChanged+=delegate{engine.SetMixerVisible(IsVisible&&page==0);engine.SetPolicyVisible(IsVisible&&page==6);};SourceInitialized+=delegate{IntPtr hwnd=new WindowInteropHelper(this).Handle;var source=HwndSource.FromHwnd(hwnd);if(source!=null)source.CompositionTarget.BackgroundColor=Colors.Transparent;var margins=new GlassMargins{Left=-1,Right=-1,Top=-1,Bottom=-1};DwmExtendFrameIntoClientArea(hwnd,ref margins);int corner=2;DwmSetWindowAttribute(hwnd,33,ref corner,4);int nativeBorder=unchecked((int)0xFFFFFFFE);DwmSetWindowAttribute(hwnd,34,ref nativeBorder,4);int dark=1;DwmSetWindowAttribute(hwnd,20,ref dark,4);ApplyBackdrop();};
            ApplyVisualStyle();
            Closing+=OnClosing;Closed+=delegate{CancelDeviceTest();tray.Visible=false;tray.Dispose();engine.Dispose();appIcons.Clear();};BuildPage();
        }
        static FontFamily BrandFont(){
            string folder=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"fonts");
            if(!File.Exists(Path.Combine(folder,"Orbitron-Variable.ttf")))return new FontFamily("Bahnschrift");
            return new FontFamily(new Uri(folder+Path.DirectorySeparatorChar,UriKind.Absolute),"./#Orbitron");
        }
        bool ShouldBeginDrag(Point point,DependencyObject source){
            if(fitToScreen||point.Y<0||point.Y>=58||point.X<0||point.X>=surface.Width)return false;
            for(var current=source;current!=null&&current!=surface;){
                if(current is ButtonBase||current is TextBoxBase||current is Selector||current is Slider||current is ScrollBar)return false;
                current=current is Visual?VisualTreeHelper.GetParent(current):LogicalTreeHelper.GetParent(current);
            }
            return true;
        }
        void OnTitlePointerDown(object sender,MouseButtonEventArgs e){
            if(e.ChangedButton!=MouseButton.Left||e.ClickCount!=1||!ShouldBeginDrag(e.GetPosition(surface),e.OriginalSource as DependencyObject))return;
            e.Handled=true;
            try{DragMove();}catch(InvalidOperationException){}
        }
        ImageSource AppIcon(string path){
            if(string.IsNullOrEmpty(path))return null;
            ImageSource cached;if(appIcons.TryGetValue(path,out cached))return cached;
            if(appIcons.Count>=64)appIcons.Clear();
            ImageSource source=null;
            try{using(var icon=System.Drawing.Icon.ExtractAssociatedIcon(path)){
                if(icon!=null){var bitmap=Imaging.CreateBitmapSourceFromHIcon(icon.Handle,Int32Rect.Empty,BitmapSizeOptions.FromWidthAndHeight(32,32));bitmap.Freeze();source=bitmap;}
            }}catch(System.Exception){}
            appIcons[path]=source;return source;
        }
        FrameworkElement AppMark(string path,double size){var source=AppIcon(path);return source==null?Theme.Glyph("apps",size):new Image{Source=source,Width=size,Height=size,Stretch=Stretch.Uniform};}
        static void Put(Canvas parent,UIElement child,double x,double y){Canvas.SetLeft(child,x);Canvas.SetTop(child,y);parent.Children.Add(child);}
        void ApplyBackdrop(){
            IntPtr hwnd=new WindowInteropHelper(this).Handle;if(hwnd==IntPtr.Zero)return;
            Color surfaceColor=VisualTheme.SurfaceColor(visualColor);
            bool opaque=visualStyle==VisualTheme.Opaque||visualStyle==VisualTheme.Studio;
            Background=visualStyle==VisualTheme.Studio?Theme.Brush("#1E2025"):opaque?new SolidColorBrush(VisualTheme.Mix(surfaceColor,Colors.Black,.45)):Brushes.Transparent;
            int gradient=opaque?0:unchecked((int)((13<<24)|(surfaceColor.B<<16)|(surfaceColor.G<<8)|surfaceColor.R));
            var accent=new AccentPolicy{State=opaque?0:4,Flags=2,GradientColor=gradient};
            IntPtr memory=Marshal.AllocHGlobal(Marshal.SizeOf(typeof(AccentPolicy)));
            try{Marshal.StructureToPtr(accent,memory,false);var data=new WindowCompositionAttributeData{Attribute=19,Data=memory,Size=Marshal.SizeOf(typeof(AccentPolicy))};
                if(!SetWindowCompositionAttribute(hwnd,ref data)&&!opaque)Background=new SolidColorBrush(VisualTheme.Alpha(surfaceColor,235));
            }catch{if(!opaque)Background=new SolidColorBrush(VisualTheme.Alpha(surfaceColor,235));}
            finally{Marshal.FreeHGlobal(memory);}
        }
        void ApplyVisualStyle(){
            if(appliedStyle==visualStyle&&appliedColor==colorHex&&appliedMotion==visualMotion)return;
            appliedStyle=visualStyle;appliedColor=colorHex;appliedMotion=visualMotion;
            bool opaque=visualStyle==VisualTheme.Opaque||visualStyle==VisualTheme.Studio;
            Color surfaceColor=VisualTheme.SurfaceColor(visualColor);
            ApplyBackdrop();
            surface.Background=visualStyle==VisualTheme.Studio?Theme.Brush("#1E2025"):Brushes.Transparent;titleLegibility.Background=visualStyle==VisualTheme.Studio?Theme.Brush("#292B31"):Brushes.Transparent;
            pageLegibility.Background=Brushes.Transparent;
            Resources["ControlFill"]=VisualTheme.ControlFill(visualStyle,visualColor);
            Resources["ControlBorder"]=new SolidColorBrush(VisualTheme.Alpha(VisualTheme.Mix(surfaceColor,Colors.White,.76),(byte)(opaque?210:174)));
            Resources["ControlHover"]=new SolidColorBrush(VisualTheme.Alpha(VisualTheme.Mix(surfaceColor,Colors.White,.36),142));
            Resources["ComboFill"]=new SolidColorBrush(VisualTheme.Alpha(VisualTheme.Mix(surfaceColor,Colors.White,.19),(byte)(opaque?255:112)));
            Resources["PopupFill"]=new SolidColorBrush(VisualTheme.Alpha(VisualTheme.Mix(surfaceColor,Colors.Black,.20),(byte)(opaque?255:235)));
            if(visualStyle==VisualTheme.Studio){Resources["ControlFill"]=Theme.Brush("#34353D");Resources["ControlBorder"]=Theme.Brush("#53535D");Resources["ControlHover"]=Theme.Brush("#44434A");Resources["ComboFill"]=Theme.Brush("#313239");Resources["PopupFill"]=Theme.Brush("#292B31");Resources["PrimaryAccent"]=Copper;Resources["SecondaryAccent"]=Teal;Resources["ThemeText"]=Theme.Text;Resources["ThemeMuted"]=Theme.Muted;Resources["ThemeTrack"]=Theme.Brush("#42434B");}foreach(var c in cards)c.SetMaterial(visualStyle,visualColor,visualMotion);
            RefreshNav();
        }
        void RefreshPaletteButtons(){foreach(var pair in paletteButtons){bool selected=pair.Key==activePalette;pair.Value.Background=Theme.Brush(selected?"#493F3C":"#292B32");pair.Value.BorderBrush=selected?Theme.Text:Theme.Brush("#45454D");pair.Value.BorderThickness=new Thickness(selected?2:1);}}
        void SelectPalette(string id){
            id=PalettePreset.Normalize(id);if(id==activePalette)return;activePalette=id;Theme.ApplyPalette(id);RefreshPaletteButtons();RefreshNav();
            if(state!=null)state.Settings.Palette=id;engine.SetPalette(id);
        }
        void RefreshNav(){for(int i=0;i<nav.Count;i++){bool selected=i==page;nav[i].Background=selected&&visualStyle==VisualTheme.Studio?Theme.Brush("#493F3C"):selected?new SolidColorBrush(VisualTheme.Alpha(VisualTheme.Mix(VisualTheme.SurfaceColor(visualColor),Colors.White,.25),(byte)(visualStyle==VisualTheme.Opaque?255:110))):Brushes.Transparent;nav[i].BorderBrush=selected&&visualStyle==VisualTheme.Studio?Copper:selected?(Brush)Resources["ControlBorder"]:Brushes.Transparent;nav[i].BorderThickness=selected?new Thickness(1):new Thickness(0);}}
        void SaveAppearance(){if(state!=null){state.Settings.Style=visualStyle;state.Settings.GlassColor=colorHex;state.Settings.Motion=visualMotion;state.Settings.MotionConfirmed=visualMotion||state.Settings.MotionConfirmed;}engine.SetAppearance(currentScale,visualStyle,colorHex,visualMotion);}
        GlassCard Card(double w,double h,double radius=18){var c=new GlassCard(radius){Width=w,Height=h};cards.Add(c);c.SetMaterial(visualStyle,visualColor,visualMotion);return c;}
        Button Button(string label,Action action,double width,bool accent=false){var b=new Button{Content=label,Width=width,Height=40};if(accent){b.Background=new LinearGradientBrush((Color)ColorConverter.ConvertFromString("#327C7C7C"),(Color)ColorConverter.ConvertFromString("#395A5A5A"),35);b.BorderBrush=Theme.Brush("#80E2E2E2");}b.Click+=delegate{action();};return b;}
        Button IconButton(string icon,string tip,Action action){var b=Button("",action,36);b.Height=36;b.Padding=new Thickness(9);b.Content=Theme.Glyph(icon,16);b.ToolTip=tip;b.Background=Brushes.Transparent;b.BorderThickness=new Thickness(0);return b;}
        Button NavButton(string icon,string text,Action action){var panel=new Grid{Width=166};panel.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(24)});panel.ColumnDefinitions.Add(new ColumnDefinition{Width=GridLength.Auto});var glyph=Theme.Glyph(icon,18);glyph.HorizontalAlignment=HorizontalAlignment.Center;Grid.SetColumn(glyph,0);panel.Children.Add(glyph);var label=Theme.Label(text,13);label.Margin=new Thickness(14,0,0,0);Grid.SetColumn(label,1);panel.Children.Add(label);var b=Button("",action,194);b.Content=panel;b.ToolTip=text;b.HorizontalContentAlignment=HorizontalAlignment.Left;b.Height=44;b.Padding=new Thickness(14,0,14,0);b.Background=Brushes.Transparent;b.BorderBrush=Brushes.Transparent;b.BorderThickness=new Thickness(0);return b;}
        void ToggleFit(){
            IntPtr hwnd=new WindowInteropHelper(this).Handle;if(hwnd==IntPtr.Zero)return;
            if(!fitToScreen){
                NativeRect before;if(!GetWindowRect(hwnd,out before))return;
                restoreBounds=System.Drawing.Rectangle.FromLTRB(before.Left,before.Top,before.Right,before.Bottom);
                var area=Forms.Screen.FromHandle(hwnd).WorkingArea;
                fitToScreen=SetWindowPos(hwnd,IntPtr.Zero,area.Left,area.Top,area.Width,area.Height,0x0004|0x0010);
            }else{
                fitToScreen=false;
                SetWindowPos(hwnd,IntPtr.Zero,restoreBounds.Left,restoreBounds.Top,restoreBounds.Width,restoreBounds.Height,0x0004|0x0010);
            }
        }
        // Rule flags and live status update existing controls; they do not change list structure.
        string PageStructure(){return state==null?"":page+"|"+string.Join(";",state.Monitors.Select(m=>m.Id+m.Name))+"|"+string.Join(";",state.Endpoints.Select(e=>e.Id))+"|"+string.Join(";",state.Settings.Bindings.Select(p=>p.Key+p.Value))+"|"+string.Join(";",state.Apps.Select(a=>a.Path+"\t"+a.Name))+ExtraStructure()+PolicyStructure();}
        void OnEngineState(EngineState update){if(exiting)return;lock(updateGate){pendingState=update;if(updateQueued)return;updateQueued=true;}Dispatcher.BeginInvoke(new Action(delegate{EngineState latest;lock(updateGate){latest=pendingState;pendingState=null;updateQueued=false;}if(exiting)return;state=latest;if(!scaleSet){scaleSet=true;ApplyScale(state.Settings.Scale,false);}if(!IsVisible)return;
                if(PageStructure()!=structure&&!mixerWidgets.Values.Any(w=>w.Slider.IsMouseCaptureWithin))BuildPage();else UpdateLive();}));}
        void UpdateLive(){if(state==null)return;int enabled=state.Apps.Count(a=>a.Enabled);modeLabel.Text=state.Paused?"●  已暂停 · 保留当前输出":state.Running?"●  自动跟随中 · "+enabled+" 个应用":"○  "+(enabled>0?"等待输出设备 · 请检查屏幕绑定":state.RecoveryCount>0?"规则均已关闭 · 等待恢复记录":"规则均已关闭 · 添加或开启应用");modeLabel.Foreground=state.Paused?Amber:state.Running?Green:Theme.Muted;
            toast.Text=state.Log.Length>0?state.Log[0]:"等待操作";tray.Text="ScreenEcho · "+(state.Paused?"已暂停":state.Running?"正在跟随":"待机");WorkbenchLive();PolicyLive();
            if(metricScreens!=null)metricScreens.Text=state.Monitors.Count.ToString("00");if(metricDevices!=null)metricDevices.Text=state.Endpoints.Count.ToString("00");if(metricDelay!=null)metricDelay.Text=state.Settings.DelayMs+" ms";
            if(overviewValues!=null){overviewValues[0].Text=state.Monitors.Count+" 块屏幕  ·  "+state.Endpoints.Count+" 个输出设备";overviewValues[1].Text=state.Apps.Count+" 个已配置应用";overviewValues[2].Text=state.Settings.DelayMs+" 毫秒";overviewValues[3].Text=visualMotion?"已开启":"已关闭";overviewValues[4].Text=preview?"预览模式不修改启动项":startupEnabled?"已启用":"已关闭";overviewValues[5].Text=keepRunningOnClose?"关闭按钮仅隐藏窗口":"关闭按钮退出软件";}
            foreach(var a in state.Apps){TextBlock[] labels;if(!rowText.TryGetValue(a.Path,out labels))continue;labels[0].Text=a.WindowTitle;labels[0].ToolTip=a.WindowTitle;labels[1].Text=a.Monitor+"  ·  "+a.Status;labels[2].Text=a.SubmitMs>=0?"提交 "+a.SubmitMs.ToString("0")+" ms"+(a.ObservedMs>=0?"  /  确认 +"+a.ObservedMs.ToString("0")+" ms":""):"尚未切换";
                CheckBox[] switches;if(rowSwitches.TryGetValue(a.Path,out switches)){switches[0].IsChecked=a.Enabled;switches[1].IsChecked=a.Communications;switches[1].IsEnabled=a.Enabled;}}
            if(logText!=null)logText.Text=string.Join(Environment.NewLine+Environment.NewLine,state.Log);
        }
        bool OnSurface(DependencyObject child){while(child!=null){if(child==surface)return true;child=VisualTreeHelper.GetParent(child);}return false;}
        void BuildPage(){building=true;ClearWorkbench();ClearPolicyPage();engine.SetMixerVisible(IsVisible&&page==0);engine.SetPolicyVisible(IsVisible&&page==6);if(appScroller!=null)appScrollOffset=appScroller.VerticalOffset;appScroller=null;content.Children.Clear();rowText.Clear();rowSwitches.Clear();metricScreens=metricDevices=metricDelay=null;overviewValues=null;logText=null;monitorScroller=null;previousMonitor=nextMonitor=null;cards.RemoveAll(c=>!OnSurface(c));
            RefreshNav();
            string[] titles={"音频工作台","屏幕与设备","应用规则","音频预设","设置","诊断与恢复","聚焦与限音"};string[] subtitles={"按实际设备和应用会话管理音频，不修改设备默认格式。","为屏幕绑定输出、配置离线回退，并试听指定设备。","跟随屏幕、固定输出、临时接管或交由 Windows。","在工作、游戏和夜间等使用场景之间切换。","缩放、路由延迟与后台运行。","本机运行记录与当前版本更新。","临时降低背景音，设置应用或设备的音量上限。"};
            Put(content,pageLegibility,0,0);
            Put(content,Theme.Label(titles[page],28),0,0);Put(content,Theme.Label(subtitles[page],12,Theme.Muted),1,47);
            if(page==0)Workbench();else if(page==1)DeviceWorkspace();else if(page==2)RuleWorkspace();else if(page==3)PresetsWorkspace();else if(page==4)SettingsWorkspace();else if(page==6)VolumePolicyWorkspace();else AboutPage();structure=PageStructure();building=false;if(state!=null)UpdateLive();}
        void BuildMonitorCards(double y,double height){monitorScroller=new ScrollViewer{Width=864,Height=height,HorizontalScrollBarVisibility=ScrollBarVisibility.Hidden,VerticalScrollBarVisibility=ScrollBarVisibility.Disabled};var row=new StackPanel{Orientation=Orientation.Horizontal};monitorScroller.Content=row;Put(content,monitorScroller,0,y);
            monitorScroller.ScrollChanged+=delegate{UpdateMonitorNav();};monitorScroller.PreviewMouseWheel+=delegate(object sender,MouseWheelEventArgs e){if(state==null||state.Monitors.Count<=2)return;monitorScroller.ScrollToHorizontalOffset(monitorScroller.HorizontalOffset-(e.Delta>0?440:-440));e.Handled=true;};
            if(state==null)return;foreach(var monitor in state.Monitors){var card=Card(424,height-9);card.Margin=new Thickness(0,0,state.Monitors.IndexOf(monitor)==state.Monitors.Count-1?0:16,0);row.Children.Add(card);var panel=new Canvas();card.Content(panel);int n=state.Monitors.IndexOf(monitor)+1;
                Put(panel,Theme.Glyph("screen",30),22,23);Put(panel,Theme.Label("屏幕 "+n,16),68,18);var name=Theme.Label(monitor.Name.Replace("Generic PnP Monitor","显示器"),11,Theme.Muted);name.Width=320;Put(panel,name,68,47);
                Put(panel,Theme.Label(monitor.Bounds.Width+" × "+monitor.Bounds.Height,10,Theme.Muted),22,76);Put(panel,Theme.Label("输出设备",10,Theme.Muted),300,76);
                var combo=new ComboBox{Width=382,Height=38};combo.Items.Add(new Endpoint{Id="",Name="选择输出设备"});foreach(var e in state.Endpoints)combo.Items.Add(new Endpoint{Id=e.Id,Name=NameOf(e.Id)});string id;state.Settings.Bindings.TryGetValue(monitor.Id,out id);var selected=combo.Items.Cast<Endpoint>().FirstOrDefault(e=>e.Id==id);if(selected==null&&!string.IsNullOrEmpty(id)){selected=new Endpoint{Id=id,Name="设备离线 · 保留绑定"};combo.Items.Add(selected);}combo.SelectedItem=selected??combo.Items[0];string mid=monitor.Id;combo.SelectionChanged+=delegate{if(!building){var e=combo.SelectedItem as Endpoint;if(e!=null)engine.SetBinding(mid,e.Id);}};Put(panel,combo,20,102);
            }UpdateMonitorNav();}
        void UpdateMonitorNav(){if(state==null)return;int total=state.Monitors.Count;int first=total==0?0:Math.Min(total,1+(int)Math.Round((monitorScroller==null?0:monitorScroller.HorizontalOffset)/440));int last=Math.Min(total,first+1);bool multiple=total>2;if(previousMonitor!=null)previousMonitor.IsEnabled=multiple&&first>1;if(nextMonitor!=null)nextMonitor.IsEnabled=multiple&&last<total;}
        void SettingRow(double y,string icon,string title,string description,FrameworkElement control){var c=Card(864,82);var p=new Canvas();c.Content(p);Put(content,c,0,y);Put(p,Theme.Glyph(icon,24),21,28);Put(p,Theme.Label(title,14),67,15);var detail=Theme.Label(description,11,Theme.Muted);detail.Width=525;Put(p,detail,67,45);control.VerticalAlignment=VerticalAlignment.Center;Put(p,control,control is ComboBox?604:740,control is ComboBox?22:32);}
        static readonly string[] currentRelease={"1.0.3 · 睡眠吉祥物图标","实时设备与应用会话混音，跟随、固定、临时接管及离线回退。","四套颜色预设、临时聚焦、应用及设备限音；改进后台资源开销。"};
        void AboutPage(){
            Put(content,Button("打开日志目录",delegate{Directory.CreateDirectory(Store.DirectoryPath);Process.Start("explorer.exe",Store.DirectoryPath);},142),722,0);
            Put(content,Theme.Label("运行日志",15),2,78);
            var log=Card(864,211);logText=new TextBox{IsReadOnly=true,AcceptsReturn=true,TextWrapping=TextWrapping.Wrap,Background=Brushes.Transparent,Foreground=Theme.Brush("#B6CAE1"),BorderThickness=new Thickness(0),FontFamily=new FontFamily("Consolas, Microsoft YaHei UI"),FontSize=12,Margin=new Thickness(19),VerticalScrollBarVisibility=ScrollBarVisibility.Auto};log.Content(logText);Put(content,log,0,105);
            Put(content,Theme.Label("版本更新",15),2,327);
            var update=Card(864,100,14);var body=new StackPanel{Margin=new Thickness(18,8,18,8)};body.Children.Add(Theme.Label(currentRelease[0],14,Theme.Text));for(int i=1;i<currentRelease.Length;i++)body.Children.Add(new TextBlock{Text="•  "+currentRelease[i],Width=814,TextWrapping=TextWrapping.Wrap,FontSize=10,Foreground=Theme.Muted,Margin=new Thickness(0,4,0,0)});update.Content(body);Put(content,update,0,351);
        }
        void ShowAdd(){if(state==null)return;engine.Refresh();
            var veil=new Border{Width=1120,Height=760,Background=Theme.Brush("#D008101F")};var modal=Card(650,470);modal.Content(new Border{CornerRadius=new CornerRadius(18),Background=Theme.Brush("#A0202933"),IsHitTestVisible=false});var panel=new Canvas();modal.Content(panel);veil.Child=modal;modal.HorizontalAlignment=HorizontalAlignment.Center;modal.VerticalAlignment=VerticalAlignment.Center;surface.Children.Add(veil);Action close=delegate{surface.Children.Remove(veil);cards.Remove(modal);};
            Put(panel,Theme.Label("添加跟随应用",23),25,22);Put(panel,Theme.Label("选择正在运行的应用，固定跟踪其首个主窗口。",12,Theme.Muted),26,62);Put(panel,IconButton("close","关闭",close),592,18);
            var scroll=new ScrollViewer{Width=600,Height=330};var rows=new StackPanel();scroll.Content=rows;Put(panel,scroll,25,107);
            var candidates=Native.Windows().GroupBy(w=>w.Path,StringComparer.OrdinalIgnoreCase).Select(g=>g.First()).Where(w=>!string.Equals(w.Path,Forms.Application.ExecutablePath,StringComparison.OrdinalIgnoreCase)&&!state.Apps.Any(a=>string.Equals(a.Path,w.Path,StringComparison.OrdinalIgnoreCase))).OrderBy(w=>w.ToString()).ToList();
            if(candidates.Count==0)rows.Children.Add(Theme.Label("没有新的应用窗口。打开应用后刷新再试。",13,Theme.Muted));
            foreach(var w in candidates){string path=w.Path;var b=Button("",delegate{engine.Add(path);close();},575);b.Height=60;b.Margin=new Thickness(0,0,0,8);b.ToolTip=path;var row=new Grid{Width=537};row.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(42)});row.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(1,GridUnitType.Star)});var mark=AppMark(path,30);mark.VerticalAlignment=VerticalAlignment.Center;mark.HorizontalAlignment=HorizontalAlignment.Left;Grid.SetColumn(mark,0);row.Children.Add(mark);var labels=new StackPanel{VerticalAlignment=VerticalAlignment.Center};var name=Theme.Label(Path.GetFileNameWithoutExtension(path),14);name.Width=480;var windowTitle=Theme.Label(w.Title,10,Theme.Muted);windowTitle.Width=480;windowTitle.ToolTip=w.Title;labels.Children.Add(name);labels.Children.Add(windowTitle);Grid.SetColumn(labels,1);row.Children.Add(labels);b.Content=row;rows.Children.Add(b);}}
        void Identify(){if(state==null)return;for(int i=0;i<state.Monitors.Count;i++){var m=state.Monitors[i];var card=new GlassCard(16){Width=320,Height=88};card.SetMaterial(visualStyle==VisualTheme.Opaque?VisualTheme.AcrylicFrosted:visualStyle,visualColor,false);var labels=new StackPanel{VerticalAlignment=VerticalAlignment.Center,HorizontalAlignment=HorizontalAlignment.Center};labels.Children.Add(new TextBlock{Text="屏幕 "+(i+1),FontSize=18,Foreground=Theme.Text,TextAlignment=TextAlignment.Center});labels.Children.Add(new TextBlock{Text=m.Name,FontSize=11,Foreground=Theme.Muted,TextAlignment=TextAlignment.Center,TextTrimming=TextTrimming.CharacterEllipsis,Width=278,Margin=new Thickness(0,4,0,0)});card.Content(labels);var w=new Window{Width=320,Height=88,WindowStyle=WindowStyle.None,ResizeMode=ResizeMode.NoResize,Topmost=true,ShowInTaskbar=false,Background=Brushes.Transparent,Foreground=Theme.Text,Content=card,WindowStartupLocation=WindowStartupLocation.Manual};w.SourceInitialized+=delegate{IntPtr hwnd=new WindowInteropHelper(w).Handle;var source=HwndSource.FromHwnd(hwnd);if(source!=null)source.CompositionTarget.BackgroundColor=Colors.Transparent;var margin=new GlassMargins{Left=-1,Right=-1,Top=-1,Bottom=-1};DwmExtendFrameIntoClientArea(hwnd,ref margin);int corner=2;DwmSetWindowAttribute(hwnd,33,ref corner,4);int tint=unchecked((int)((13<<24)|(visualColor.B<<16)|(visualColor.G<<8)|visualColor.R));var accent=new AccentPolicy{State=4,Flags=2,GradientColor=tint};IntPtr memory=Marshal.AllocHGlobal(Marshal.SizeOf(typeof(AccentPolicy)));try{Marshal.StructureToPtr(accent,memory,false);var data=new WindowCompositionAttributeData{Attribute=19,Data=memory,Size=Marshal.SizeOf(typeof(AccentPolicy))};SetWindowCompositionAttribute(hwnd,ref data);}finally{Marshal.FreeHGlobal(memory);}};var sourceDpi=PresentationSource.FromVisual(this);double dpi=sourceDpi==null?1:sourceDpi.CompositionTarget.TransformToDevice.M11;w.Left=(m.Bounds.Left+m.Bounds.Width/2)/dpi-160;w.Top=m.Bounds.Top/dpi+72;w.Show();var t=new System.Windows.Threading.DispatcherTimer{Interval=TimeSpan.FromSeconds(2)};t.Tick+=delegate{t.Stop();w.Close();};t.Start();}}
        void ApplyScale(double requested,bool save){if(fitToScreen)ToggleFit();var area=SystemParameters.WorkArea;double max=Math.Min(area.Width/1140,(area.Height-20)/780);currentScale=Math.Max(.5,Math.Min(requested,max));Width=1140*currentScale;Height=780*currentScale;Left=Math.Max(area.Left,Math.Min(Left,area.Right-Width));Top=Math.Max(area.Top,Math.Min(Top,area.Bottom-Height));if(save)SaveAppearance();}
        void ShowWindow(){Show();WindowState=WindowState.Normal;BuildPage();Activate();}
        void RequestExit(){quitRequested=true;Close();}
        void OnClosing(object sender,CancelEventArgs e){if(closed)return;CancelDeviceTest();e.Cancel=true;if(exiting)return;if(keepRunningOnClose&&!quitRequested){Hide();return;}exiting=true;toast.Text="正在恢复原输出…";engine.Shutdown(delegate{Dispatcher.BeginInvoke(new Action(delegate{closed=true;Close();}));});}
    }
}
