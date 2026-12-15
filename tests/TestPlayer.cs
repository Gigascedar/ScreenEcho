using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Windows.Forms;
using System.Drawing;
class TestPlayer {
    [STAThread] static void Main(string[] args){string dir=args[0];Directory.CreateDirectory(dir);string wav=Path.Combine(dir,"silent.wav");using(var w=new BinaryWriter(File.Create(wav))){int n=48000*2*60;w.Write(Encoding.ASCII.GetBytes("RIFF"));w.Write(36+n);w.Write(Encoding.ASCII.GetBytes("WAVEfmt "));w.Write(16);w.Write((short)1);w.Write((short)1);w.Write(48000);w.Write(96000);w.Write((short)2);w.Write((short)16);w.Write(Encoding.ASCII.GetBytes("data"));w.Write(n);w.Write(new byte[n]);}
        var screens=Screen.AllScreens;Array.Sort(screens,(a,b)=>a.Bounds.Left.CompareTo(b.Bounds.Left));
        var first=Make("ScreenEcho 静音测试 · 首窗口",screens[0]);Form second=null;first.Show();var player=new System.Windows.Media.MediaPlayer();player.Open(new Uri(wav));player.Volume=0;player.MediaEnded+=delegate{player.Position=TimeSpan.Zero;player.Play();};player.Play();
        var timer=new Timer{Interval=25};string last="";timer.Tick+=delegate{string file=Path.Combine(dir,"command.txt");if(!File.Exists(file))return;string cmd;try{cmd=File.ReadAllText(file);}catch{return;}if(cmd==last)return;last=cmd;
            if(cmd.StartsWith("move1")){first.Location=new Point(screens[0].Bounds.Left+70,screens[0].Bounds.Top+70);}
            else if(cmd.StartsWith("move2")){first.Location=new Point(screens[1].Bounds.Left+70,screens[1].Bounds.Top+70);}
            else if(cmd.StartsWith("restartaudio")){player.Close();player.Open(new Uri(wav));player.Volume=0;player.Play();}
            else if(cmd.StartsWith("second")){second=Make("ScreenEcho 静音测试 · 第二窗口",screens[0]);second.Show();}
            else if(cmd.StartsWith("closefirst")){first.Close();}
            else if(cmd.StartsWith("minimize")){first.WindowState=FormWindowState.Minimized;}
            else if(cmd.StartsWith("restore")){first.WindowState=FormWindowState.Normal;}
            else if(cmd.StartsWith("exit")){player.Close();if(!first.IsDisposed)first.Close();if(second!=null)second.Close();Application.ExitThread();}
            File.WriteAllText(Path.Combine(dir,"ack.txt"),cmd+"|"+(Stopwatch.GetTimestamp()*1000/Stopwatch.Frequency));
        };timer.Start();Application.Run();timer.Dispose();player.Close();}
    static Form Make(string title,Screen s){var f=new Form{Text=title,Size=new Size(360,160),StartPosition=FormStartPosition.Manual,Location=new Point(s.Bounds.Left+70,s.Bounds.Top+70),BackColor=Color.FromArgb(16,32,52),ForeColor=Color.White};f.Controls.Add(new Label{Text="ScreenEcho 自动测试\n静音播放 · 测试完成后自动关闭",Dock=DockStyle.Fill,TextAlign=ContentAlignment.MiddleCenter});return f;}
}
