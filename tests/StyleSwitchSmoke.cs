using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;
using ScreenEcho;

internal static class StyleSwitchSmoke {
    [StructLayout(LayoutKind.Sequential)] struct Rect { public int Left,Top,Right,Bottom; }
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr handle,out Rect rect);
    [STAThread] static void Main(string[] args){
        Store.Write("settings.json",new Settings{Style=VisualTheme.AcrylicLiquid,Motion=false});
        var app=new Application{ShutdownMode=ShutdownMode.OnMainWindowClose};
        var shell=new Shell(true);int step=0;IntPtr handle=IntPtr.Zero;
        var timer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(520)};
        timer.Tick+=delegate{
            try {
                if(handle==IntPtr.Zero)handle=new WindowInteropHelper(shell).Handle;
                if(new WindowInteropHelper(shell).Handle!=handle)throw new Exception("Style change recreated the window.");
                string[] names={"acrylic-liquid","acrylic-frosted","opaque"};
                Rect rect;if(!GetWindowRect(handle,out rect))throw new Exception("Window rectangle unavailable.");
                using(var bitmap=new Bitmap(rect.Right-rect.Left,rect.Bottom-rect.Top))using(var graphics=Graphics.FromImage(bitmap)){graphics.CopyFromScreen(rect.Left,rect.Top,0,0,bitmap.Size);bitmap.Save(Path.Combine(args[0],names[step]+".png"),ImageFormat.Png);}
                step++;if(step==names.Length){timer.Stop();File.WriteAllText(Path.Combine(args[0],"result.txt"),"PASS: three backdrop styles switched on one window handle");shell.Close();}
                else {typeof(Shell).GetField("visualStyle",BindingFlags.NonPublic|BindingFlags.Instance).SetValue(shell,names[step]);typeof(Shell).GetMethod("ApplyVisualStyle",BindingFlags.NonPublic|BindingFlags.Instance).Invoke(shell,null);typeof(Shell).GetMethod("SaveAppearance",BindingFlags.NonPublic|BindingFlags.Instance).Invoke(shell,null);}
            }catch(Exception ex){timer.Stop();File.WriteAllText(Path.Combine(args[0],"result.txt"),ex.ToString());Environment.ExitCode=1;shell.Close();}
        };
        shell.Loaded+=delegate{timer.Start();};app.Run(shell);
    }
}
