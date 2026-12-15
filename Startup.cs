using System;
using System.IO;
using System.Windows.Forms;
using Microsoft.Win32;

namespace ScreenEcho {
    public sealed class StartupRegistration {
        public const string RunKey=@"Software\Microsoft\Windows\CurrentVersion\Run";
        const string ValueName="ScreenEcho";
        static readonly string[] LegacyValueNames={"ScreenAural","ScreenSound"};
        readonly string keyPath,executable;
        public StartupRegistration(string path=null,string executablePath=null){keyPath=path??RunKey;executable=executablePath??Application.ExecutablePath;}
        public bool IsEnabled(){
            try{using(var key=Registry.CurrentUser.OpenSubKey(keyPath,false)){
                if(key==null)return false;
                if(key.GetValue(ValueName) is string)return true;
                foreach(var name in LegacyValueNames)if(key.GetValue(name) is string)return true;
                return false;
            }}catch(System.Security.SecurityException){return false;}catch(UnauthorizedAccessException){return false;}
        }
        public void SetEnabled(bool enabled){
            using(var key=Registry.CurrentUser.CreateSubKey(keyPath)){
                if(enabled){if(!File.Exists(executable))throw new FileNotFoundException("自启动程序不存在",executable);key.SetValue(ValueName,"\""+executable+"\" --startup",RegistryValueKind.String);}
                else key.DeleteValue(ValueName,false);
                foreach(var name in LegacyValueNames)key.DeleteValue(name,false);
            }
            if(IsEnabled()!=enabled)throw new InvalidOperationException("Windows 开机自启动设置未生效。");
        }
        public void RefreshPath(){if(IsEnabled())SetEnabled(true);}
        public string Command(){using(var key=Registry.CurrentUser.OpenSubKey(keyPath,false))return key==null?null:key.GetValue(ValueName) as string;}
    }
}
