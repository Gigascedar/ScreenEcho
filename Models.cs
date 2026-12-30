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
    public sealed class AppRule { public string Path; public bool Enabled=true; public bool Communications; public string Mode="follow", FixedEndpoint; }
    public sealed class Settings {
        public Dictionary<string,string> Bindings=new Dictionary<string,string>();
        public List<AppRule> Rules=new List<AppRule>();
        public int DelayMs=120; public double Scale=1.0;
        // Glass remains only to migrate configurations written before 0.3.5.
        public bool Glass=true,Motion=false,MotionConfirmed=false;
        public int AppearanceRevision; public string Style,GlassColor="#1C2229",Palette="champagne";
        public bool KeepRunningOnClose=false; public string FallbackMode="keep",FallbackEndpoint; public List<AudioProfile> Profiles=new List<AudioProfile>(); public Dictionary<string,float> AppLimits=new Dictionary<string,float>(); public Dictionary<string,float> DeviceLimits=new Dictionary<string,float>();
    }

    public sealed class AudioProfile {
        public string Name;
        public Dictionary<string,string> Bindings=new Dictionary<string,string>();
        public List<AppRule> Rules=new List<AppRule>();
        public int DelayMs=120;
        public string FallbackMode="keep",FallbackEndpoint;
    }
    public static class RoutingModes {
        public static string Mode(string mode){return mode=="fixed"?"fixed":mode=="windows"?"windows":"follow";}
        public static string Fallback(string mode){return mode=="original"?"original":mode=="device"?"device":"keep";}
        public static bool Available(string id,IEnumerable<Endpoint> endpoints){return !string.IsNullOrEmpty(id)&&endpoints.Any(e=>string.Equals(e.Id,id,StringComparison.OrdinalIgnoreCase));}
        public static string Resolve(string target,string fallbackMode,string fallback,IEnumerable<Endpoint> devices){
            if(Available(target,devices))return target;
            return Fallback(fallbackMode)=="device"&&Available(fallback,devices)?fallback:null;
        }
        public static AppRule Clone(AppRule r){return new AppRule{Path=r.Path,Enabled=r.Enabled,Communications=r.Communications,Mode=Mode(r.Mode),FixedEndpoint=r.FixedEndpoint};}
    }

    public sealed class Recovery { public string Path; public int Role; public string Original, LastWritten; public List<string> Written=new List<string>(); }
    public static class Store {
        // Keep the previous settings location so a rebrand never drops bindings or recovery records.
        internal static bool IsPreview { get { return Path.GetFileName(Application.ExecutablePath).Equals("ScreenEcho.Preview.exe",StringComparison.OrdinalIgnoreCase); } }
        public static readonly string DirectoryPath = IsPreview || Path.GetFileName(Application.ExecutablePath).Equals("ScreenEcho.Tests.exe",StringComparison.OrdinalIgnoreCase)
            ? Path.Combine(AppDomain.CurrentDomain.BaseDirectory,Path.GetFileNameWithoutExtension(Application.ExecutablePath)+"-data")
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"ScreenSound");
        static JavaScriptSerializer json=new JavaScriptSerializer();
        public static T Read<T>(string name,T fallback) {string p=Path.Combine(DirectoryPath,name);if(!File.Exists(p))return fallback;return json.Deserialize<T>(File.ReadAllText(p,Encoding.UTF8));}
        public static void Write(string name,object value) {
            Directory.CreateDirectory(DirectoryPath);string p=Path.Combine(DirectoryPath,name),temp=p+".tmp";File.WriteAllText(temp,json.Serialize(value),new UTF8Encoding(false));
            if(File.Exists(p))File.Replace(temp,p,null);else File.Move(temp,p);
        }
        public static void Log(string text){try{Directory.CreateDirectory(DirectoryPath);string path=Path.Combine(DirectoryPath,"activity.log");if(File.Exists(path)&&new FileInfo(path).Length>2*1024*1024)File.WriteAllText(path,"");File.AppendAllText(path,DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss ")+text+Environment.NewLine,Encoding.UTF8);}catch{}}
    }
}
