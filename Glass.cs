using System;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;

namespace ScreenEcho {
    public static class Theme {
        public static Brush Text=Brush("#F0F0F0"),Muted=Brush("#C3C3C3"),Cyan=Brush("#83D7F5");
        public static Brush Brush(string color){return new SolidColorBrush((Color)ColorConverter.ConvertFromString(color));}
        public static BitmapSource Art(string name){using(var s=Assembly.GetExecutingAssembly().GetManifestResourceStream(name)){var b=new BitmapImage();b.BeginInit();b.CacheOption=BitmapCacheOption.OnLoad;b.DecodePixelWidth=256;b.StreamSource=s;b.EndInit();b.Freeze();return b;}}
        public static TextBlock Label(string text,double size,Brush color=null){return new TextBlock{Text=text,FontSize=size,Foreground=color??Text,VerticalAlignment=VerticalAlignment.Center,TextTrimming=TextTrimming.CharacterEllipsis};}
        public static FrameworkElement Glyph(string name,double size=20){
            string path;
            switch(name){
                case "screen":path="M3,3 L21,3 21,16 3,16 Z M8,21 L16,21 M12,16 L12,21";break;
                case "apps":path="M3,3 L10,3 10,10 3,10 Z M14,3 L21,3 21,10 14,10 Z M3,14 L10,14 10,21 3,21 Z M14,14 L21,14 21,21 14,21 Z";break;
                case "sliders":path="M4,4 L4,20 M12,4 L12,20 M20,4 L20,20 M1,8 L7,8 M9,16 L15,16 M17,10 L23,10";break;
                case "spark":path="M12,1 L15,9 23,12 15,15 12,23 9,15 1,12 9,9 Z";break;
                case "log":path="M5,2 L19,2 19,22 5,22 Z M8,7 L16,7 M8,12 L16,12 M8,17 L13,17";break;
                case "news":path="M4,3 L18,3 18,21 4,21 Z M18,7 L21,7 21,18 Q21,21 18,21 M7,7 L15,7 M7,11 L15,11 M7,15 L15,15";break;
                case "gear":path="M10,2 L14,2 14.7,4.4 16.5,5.2 18.7,4 21,6.3 19.8,8.5 20.6,10.3 23,11 23,13 20.6,13.7 19.8,15.5 21,17.7 18.7,20 16.5,18.8 14.7,19.6 14,22 10,22 9.3,19.6 7.5,18.8 5.3,20 3,17.7 4.2,15.5 3.4,13.7 1,13 1,11 3.4,10.3 4.2,8.5 3,6.3 5.3,4 7.5,5.2 9.3,4.4 Z M9,12 A3,3 0 1 0 15,12 A3,3 0 1 0 9,12";break;
                case "play":path="M7,3 L21,12 7,21 Z";break;
                case "pause":path="M7,4 L7,20 M17,4 L17,20";break;
                case "restore":path="M3,10 C4,2 17,1 21,9 C25,19 10,26 5,17 M3,3 L3,10 10,10";break;
                case "audio":path="M3,9 L7,9 12,4 12,20 7,15 3,15 Z M16,8 C20,10 20,14 16,16 M19,4 C27,9 27,15 19,20";break;
                case "refresh":path="M3,10 C5,1 18,0 21,9 M21,3 L21,9 15,9 M21,14 C19,23 6,24 3,15 M3,21 L3,15 9,15";break;
                case "check":path="M4,12 L9,17 21,5";break;
                case "plus":path="M12,3 L12,21 M3,12 L21,12";break;
                case "close":path="M5,5 L19,19 M19,5 L5,19";break;
                case "menu":path="M3,6 L21,6 M3,12 L21,12 M3,18 L21,18";break;
                case "maximize":path="M4,4 L20,4 20,20 4,20 Z";break;
                default:path="M3,12 L21,12";break;
            }
            var p=new System.Windows.Shapes.Path{Data=Geometry.Parse(path),Stroke=Cyan,StrokeThickness=1.65,StrokeStartLineCap=PenLineCap.Round,StrokeEndLineCap=PenLineCap.Round,StrokeLineJoin=PenLineJoin.Round,Stretch=Stretch.Uniform,Width=size,Height=size};return p;
        }
    }
    public static class VisualTheme {
        public const string Opaque="opaque",AcrylicFrosted="acrylic-frosted",AcrylicLiquid="acrylic-liquid";
        public static string NormalizeStyle(string style,bool legacyGlass){
            if(style==Opaque||style==AcrylicFrosted||style==AcrylicLiquid)return style;
            if(style=="transparent-acrylic")return AcrylicFrosted;
            if(style=="transparent-liquid")return AcrylicLiquid;
            return legacyGlass?AcrylicLiquid:Opaque;
        }
        public static bool IsLiquid(string style){return style==AcrylicLiquid;}
        public static Color ParseColor(string hex){
            if(!string.IsNullOrEmpty(hex)&&hex.Length==7&&hex[0]=='#')try{return (Color)ColorConverter.ConvertFromString(hex);}catch{}
            return Color.FromRgb(28,34,41);
        }
        public static string ColorHex(Color color){return "#"+color.R.ToString("X2")+color.G.ToString("X2")+color.B.ToString("X2");}
        public static Color Mix(Color a,Color b,double fraction){fraction=Math.Max(0,Math.Min(1,fraction));return Color.FromRgb((byte)Math.Round(a.R+(b.R-a.R)*fraction),(byte)Math.Round(a.G+(b.G-a.G)*fraction),(byte)Math.Round(a.B+(b.B-a.B)*fraction));}
        public static Color Alpha(Color color,byte alpha){return Color.FromArgb(alpha,color.R,color.G,color.B);}
        public static Color SurfaceColor(Color requested){double luminance=.2126*requested.R+.7152*requested.G+.0722*requested.B;return luminance>108?Mix(requested,Colors.Black,1-108/luminance):requested;}
        public static Brush Fill(string style,Color color){
            color=SurfaceColor(color);
            if(style==Opaque)return new SolidColorBrush(Mix(color,Colors.Black,.18));
            bool liquid=IsLiquid(style);
            Color top=Mix(color,Colors.White,liquid?.08:.19),middle=Mix(color,Colors.White,liquid?.24:.36),bottom=Mix(color,Colors.Black,.35);
            byte a=(byte)(liquid?106:116);
            return new LinearGradientBrush(new GradientStopCollection{
                new GradientStop(Alpha(top,a),0),
                new GradientStop(Alpha(middle,(byte)(liquid?48:75)),.54),
                new GradientStop(Alpha(bottom,(byte)(liquid?98:125)),1)
            },100);
        }
        public static Brush ControlFill(string style,Color color){
            color=SurfaceColor(color);
            if(style==Opaque)return new SolidColorBrush(Mix(color,Colors.White,.10));
            byte a=114;
            return new LinearGradientBrush(new GradientStopCollection{
                new GradientStop(Alpha(Mix(color,Colors.White,.22),a),0),
                new GradientStop(Alpha(Mix(color,Colors.White,.37),(byte)(a*.56)),.52),
                new GradientStop(Alpha(color,a),1)
            },45);
        }
    }
    public sealed class GlassCard:Grid {
        readonly Border lens=new Border(),tint=new Border(),rim=new Border();readonly RadialGradientBrush glint;
        readonly Rectangle pane;string style;Color color;bool motion;int lastMove;
        public GlassCard(double radius=20){ClipToBounds=false;
            lens.CornerRadius=tint.CornerRadius=rim.CornerRadius=new CornerRadius(radius);
            pane=new Rectangle{RadiusX=radius,RadiusY=radius};lens.Child=pane;
            rim.BorderThickness=new Thickness(1);
            glint=new RadialGradientBrush(Color.FromArgb(52,245,245,245),Colors.Transparent){RadiusX=.6,RadiusY=.7,Center=new Point(.2,0),GradientOrigin=new Point(.2,0)};
            var shine=new Border{CornerRadius=new CornerRadius(radius),Background=glint,IsHitTestVisible=false};Children.Add(lens);Children.Add(tint);Children.Add(shine);Children.Add(rim);lens.IsHitTestVisible=tint.IsHitTestVisible=rim.IsHitTestVisible=false;
            MouseMove+=delegate(object sender,MouseEventArgs e){
                if(!motion||style==VisualTheme.Opaque)return;
                int now=Environment.TickCount;if(unchecked((uint)(now-lastMove))<32)return;lastMove=now;
                var p=e.GetPosition(this);double x=p.X/Math.Max(1,ActualWidth),y=p.Y/Math.Max(1,ActualHeight);
                glint.Center=glint.GradientOrigin=new Point(x,y);
            };
            SetMaterial(VisualTheme.AcrylicLiquid,VisualTheme.ParseColor(null),false);
        }
        public void SetMaterial(string nextStyle,Color nextColor,bool animate){
            if(style==nextStyle&&color==nextColor&&motion==animate)return;
            style=nextStyle;color=nextColor;motion=animate;
            pane.Fill=VisualTheme.Fill(style,color);
            bool liquid=VisualTheme.IsLiquid(style);
            tint.Background=style==VisualTheme.Opaque?Brushes.Transparent:(Brush)new LinearGradientBrush(Color.FromArgb((byte)(liquid?38:18),255,255,255),Color.FromArgb(3,255,255,255),90);
            glint.Opacity=style==VisualTheme.Opaque?0:liquid?1:.23;
            if(!motion)glint.Center=glint.GradientOrigin=new Point(.2,0);
            rim.BorderBrush=new LinearGradientBrush(new GradientStopCollection{
                new GradientStop(Color.FromArgb((byte)(liquid?166:125),250,250,250),0),
                new GradientStop(Color.FromArgb((byte)(liquid?43:31),225,225,225),.45),
                new GradientStop(Color.FromArgb((byte)(liquid?108:76),245,245,245),1)
            },70);
        }
        public void Content(UIElement content){Children.Add(content);}
    }
}

