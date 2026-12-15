using System;
using System.IO;
using Microsoft.Win32;
using ScreenEcho;

internal static class StartupSmoke {
    static void Check(bool ok,string message){if(!ok)throw new Exception(message);}
    static int Main(string[] args){
        string path=@"Software\ScreenSound\Tests\Run-"+Guid.NewGuid().ToString("N");
        try {
            var oldVersion=new StartupRegistration(path,args[0]);
            var current=new StartupRegistration(path,args[1]);
            Check(!oldVersion.IsEnabled(),"initially disabled");
            oldVersion.SetEnabled(true);
            Check(oldVersion.IsEnabled()&&oldVersion.Command()=="\""+args[0]+"\" --startup","registration quotes path and starts in tray");
            current.RefreshPath();
            Check(current.Command()=="\""+args[1]+"\" --startup","existing registration points to current version");
            current.SetEnabled(false);
            Check(!current.IsEnabled()&&current.Command()==null,"unchecking removes the Run value");
            foreach(var legacy in new[]{"ScreenSound","ScreenAural"}){
                using(var key=Registry.CurrentUser.CreateSubKey(path))key.SetValue(legacy,"\""+args[0]+"\" --startup",RegistryValueKind.String);
                Check(current.IsEnabled(),"legacy startup registration is recognized: "+legacy);
                current.RefreshPath();
                using(var key=Registry.CurrentUser.OpenSubKey(path,false))Check(key.GetValue(legacy)==null,"legacy startup entry was removed after migration");
                Check(current.Command()=="\""+args[1]+"\" --startup","legacy startup now points to ScreenEcho");
                current.SetEnabled(false);
                Check(!current.IsEnabled(),"disabling startup removes migrated registration");
            }
            Console.WriteLine("Autostart smoke passed: register, version refresh, legacy migration, remove");return 0;
        }catch(Exception ex){Console.WriteLine(ex);return 1;}
        finally {Registry.CurrentUser.DeleteSubKeyTree(path,false);}
    }
}
