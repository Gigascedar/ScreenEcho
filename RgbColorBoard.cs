using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;

namespace ScreenEcho {
    // A local RGB editor: no screen sampling, opacity channel or external service.
    public sealed class RgbColorBoard : Canvas {
        const double SquareWidth=340,SquareHeight=210,HueWidth=340;
        readonly Border square=new Border{Width=SquareWidth,Height=SquareHeight,CornerRadius=new CornerRadius(10),ClipToBounds=true};
        readonly Border hueBar=new Border{Width=HueWidth,Height=19,CornerRadius=new CornerRadius(7),ClipToBounds=true};
        readonly Ellipse squareMarker=new Ellipse{Width=14,Height=14,Stroke=Brushes.White,StrokeThickness=2,Fill=Brushes.Transparent,IsHitTestVisible=false};
        readonly Border hueMarker=new Border{Width=7,Height=25,CornerRadius=new CornerRadius(3),BorderBrush=Brushes.White,BorderThickness=new Thickness(2),IsHitTestVisible=false};
        readonly Border preview=new Border{Width=145,Height=72,CornerRadius=new CornerRadius(12),BorderBrush=new SolidColorBrush(Color.FromArgb(170,220,230,238)),BorderThickness=new Thickness(1)};
        readonly TextBox[] rgb=new TextBox[3];readonly TextBox hex;
        double hue,saturation,value;
        public Color SelectedColor {get;private set;}

        public RgbColorBoard(Color initial){Width=520;Height=320;
            var layers=new Grid{Width=SquareWidth,Height=SquareHeight};
            var hueBase=new Border{Background=new SolidColorBrush(Colors.Red)};layers.Children.Add(hueBase);
            layers.Children.Add(new Border{IsHitTestVisible=false,Background=new LinearGradientBrush(Colors.White,Color.FromArgb(0,255,255,255),0)});
            layers.Children.Add(new Border{IsHitTestVisible=false,Background=new LinearGradientBrush(Colors.Transparent,Colors.Black,90)});
            square.Child=layers;Children.Add(square);Children.Add(squareMarker);
            square.MouseLeftButtonDown+=delegate(object sender,MouseButtonEventArgs e){square.CaptureMouse();SetSquare(e.GetPosition(square));e.Handled=true;};
            square.MouseMove+=delegate(object sender,MouseEventArgs e){if(square.IsMouseCaptured&&e.LeftButton==MouseButtonState.Pressed)SetSquare(e.GetPosition(square));};
            square.MouseLeftButtonUp+=delegate{square.ReleaseMouseCapture();};
            var rainbow=new LinearGradientBrush{StartPoint=new Point(0,0),EndPoint=new Point(1,0)};
            Color[] stops={Colors.Red,Colors.Yellow,Colors.Lime,Colors.Cyan,Colors.Blue,Colors.Magenta,Colors.Red};
            for(int i=0;i<stops.Length;i++)rainbow.GradientStops.Add(new GradientStop(stops[i],i/6.0));
            hueBar.Background=rainbow;SetTop(hueBar,222);Children.Add(hueBar);Children.Add(hueMarker);
            hueBar.MouseLeftButtonDown+=delegate(object sender,MouseButtonEventArgs e){hueBar.CaptureMouse();SetHue(e.GetPosition(hueBar).X);e.Handled=true;};
            hueBar.MouseMove+=delegate(object sender,MouseEventArgs e){if(hueBar.IsMouseCaptured&&e.LeftButton==MouseButtonState.Pressed)SetHue(e.GetPosition(hueBar).X);};
            hueBar.MouseLeftButtonUp+=delegate{hueBar.ReleaseMouseCapture();};
            SetLeft(preview,370);Children.Add(preview);
            var hexLabel=Label("HEX",370,83);Children.Add(hexLabel);
            hex=Input(145,370,103);Children.Add(hex);hex.LostKeyboardFocus+=delegate{Color parsed;if(TryHex(hex.Text,out parsed))SetColor(parsed);};
            string[] labels={"R  红色","G  绿色","B  蓝色"};
            for(int i=0;i<3;i++){int x=i*113;Children.Add(Label(labels[i],x,260));rgb[i]=Input(98,x,281);Children.Add(rgb[i]);rgb[i].LostKeyboardFocus+=delegate{Color parsed;if(TryRgb(out parsed))SetColor(parsed);};}
            SetColor(initial);
        }
        static TextBlock Label(string text,double x,double y){var label=new TextBlock{Text=text,FontSize=11,Foreground=new SolidColorBrush(Color.FromRgb(202,213,223))};SetLeft(label,x);SetTop(label,y);return label;}
        static TextBox Input(double width,double x,double y){var box=new TextBox{Width=width,Height=35,FontSize=13,Padding=new Thickness(9,5,6,4),Foreground=Brushes.White,Background=new SolidColorBrush(Color.FromArgb(92,70,79,90)),BorderBrush=new SolidColorBrush(Color.FromArgb(160,170,190,205)),BorderThickness=new Thickness(1)};SetLeft(box,x);SetTop(box,y);return box;}
        static bool TryHex(string text,out Color color){color=Colors.Black;if(text==null||text.Length!=7||text[0]!='#')return false;uint packed;if(!uint.TryParse(text.Substring(1),NumberStyles.HexNumber,CultureInfo.InvariantCulture,out packed))return false;color=Color.FromRgb((byte)(packed>>16),(byte)(packed>>8),(byte)packed);return true;}
        bool TryRgb(out Color color){color=Colors.Black;byte r,g,b;if(!byte.TryParse(rgb[0].Text,out r)||!byte.TryParse(rgb[1].Text,out g)||!byte.TryParse(rgb[2].Text,out b))return false;color=Color.FromRgb(r,g,b);return true;}
        public bool CommitInputs(){Color parsed;if(hex.Text!=VisualTheme.ColorHex(SelectedColor)){if(!TryHex(hex.Text,out parsed))return false;SetColor(parsed);return true;}if(rgb[0].Text!=SelectedColor.R.ToString()||rgb[1].Text!=SelectedColor.G.ToString()||rgb[2].Text!=SelectedColor.B.ToString()){if(!TryRgb(out parsed))return false;SetColor(parsed);return true;}return true;}
        public void SetColor(Color color){SelectedColor=color;ToHsv(color,out hue,out saturation,out value);Refresh();}
        void SetSquare(Point point){saturation=Math.Max(0,Math.Min(1,point.X/SquareWidth));value=1-Math.Max(0,Math.Min(1,point.Y/SquareHeight));SelectedColor=FromHsv(hue,saturation,value);Refresh();}
        void SetHue(double x){hue=Math.Max(0,Math.Min(1,x/HueWidth))*360;SelectedColor=FromHsv(hue,saturation,value);Refresh();}
        void Refresh(){
            ((Border)((Grid)square.Child).Children[0]).Background=new SolidColorBrush(FromHsv(hue,1,1));
            SetLeft(squareMarker,Math.Max(0,Math.Min(SquareWidth-14,saturation*SquareWidth-7)));SetTop(squareMarker,Math.Max(0,Math.Min(SquareHeight-14,(1-value)*SquareHeight-7)));
            SetLeft(hueMarker,Math.Max(0,Math.Min(HueWidth-7,hue/360*HueWidth-3)));SetTop(hueMarker,219);
            preview.Background=new SolidColorBrush(SelectedColor);
            rgb[0].Text=SelectedColor.R.ToString();rgb[1].Text=SelectedColor.G.ToString();rgb[2].Text=SelectedColor.B.ToString();hex.Text=VisualTheme.ColorHex(SelectedColor);
        }
        static Color FromHsv(double h,double s,double v){double c=v*s,x=c*(1-Math.Abs((h/60)%2-1)),m=v-c;double r=0,g=0,b=0;if(h<60){r=c;g=x;}else if(h<120){r=x;g=c;}else if(h<180){g=c;b=x;}else if(h<240){g=x;b=c;}else if(h<300){r=x;b=c;}else{r=c;b=x;}return Color.FromRgb((byte)Math.Round((r+m)*255),(byte)Math.Round((g+m)*255),(byte)Math.Round((b+m)*255));}
        static void ToHsv(Color color,out double h,out double s,out double v){double r=color.R/255.0,g=color.G/255.0,b=color.B/255.0;double max=Math.Max(r,Math.Max(g,b)),min=Math.Min(r,Math.Min(g,b)),delta=max-min;v=max;s=max==0?0:delta/max;h=0;if(delta==0)return;if(max==r)h=60*((g-b)/delta%6);else if(max==g)h=60*((b-r)/delta+2);else h=60*((r-g)/delta+4);if(h<0)h+=360;}
    }
}
