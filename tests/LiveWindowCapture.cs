using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Reflection;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using ScreenEcho;

internal static class LiveWindowCapture {
    [StructLayout(LayoutKind.Sequential)] struct Rect { public int Left,Top,Right,Bottom; }
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr hwnd,out Rect rect);

    [STAThread] static void Main(string[] args) {
        if(args.Length>3){Store.Write("settings.json",new Settings{Style=args[3],GlassColor=args.Length>4?args[4]:"#1C2229",Motion=false});}
        var app=new System.Windows.Application{ShutdownMode=ShutdownMode.OnMainWindowClose};
        var shell=new Shell(true);
        Window backdrop=null;
        if(args.Length>1&&args[1]=="light") {
            var rows=new StackPanel{Margin=new Thickness(32)};
            for(int i=0;i<18;i++)rows.Children.Add(new TextBlock{Text="Sample document row "+(i+1)+"    ScreenEcho transparency and control contrast",FontSize=18,Foreground=System.Windows.Media.Brushes.DarkSlateGray,Margin=new Thickness(0,0,0,24)});
            backdrop=new Window{Width=1140,Height=780,WindowStyle=WindowStyle.None,ResizeMode=ResizeMode.NoResize,WindowStartupLocation=WindowStartupLocation.CenterScreen,ShowInTaskbar=false,Background=new SolidColorBrush(System.Windows.Media.Color.FromRgb(239,241,243)),Content=rows};
            app.MainWindow=shell;
            backdrop.Show();
        }
        var timer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(700)};
        timer.Tick+=delegate {
            timer.Stop();
            try {
                Rect r;
                if(!GetWindowRect(new WindowInteropHelper(shell).Handle,out r))throw new Exception("GetWindowRect failed");
                using(var image=new Bitmap(r.Right-r.Left,r.Bottom-r.Top))
                using(var graphics=Graphics.FromImage(image)) {
                    graphics.CopyFromScreen(r.Left,r.Top,0,0,image.Size);
                    image.Save(args[0],ImageFormat.Png);
                }
            } finally {
                int holdMs;
                if(args.Length>1&&int.TryParse(args[1],out holdMs)&&holdMs>0){var closeTimer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(holdMs)};closeTimer.Tick+=delegate{closeTimer.Stop();shell.Close();};closeTimer.Start();}
                else {shell.Close();if(backdrop!=null)backdrop.Close();}
            }
        };
        shell.Loaded+=delegate{
            int page;if(args.Length>2&&int.TryParse(args[2],out page)&&page>=0&&page<=5){typeof(Shell).GetField("page",BindingFlags.NonPublic|BindingFlags.Instance).SetValue(shell,page);typeof(Shell).GetMethod("BuildPage",BindingFlags.NonPublic|BindingFlags.Instance).Invoke(shell,null);}
            timer.Start();
        };
        app.Run(shell);
    }
}
