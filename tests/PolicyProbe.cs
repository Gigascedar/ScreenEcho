using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Web.Script.Serialization;
using ScreenEcho;
class PolicyProbe {
    [STAThread] static void Main(string[] args){var report=new List<object>();using(var policy=new AudioPolicy()){
        foreach(var process in Process.GetProcesses().Where(p=>p.ProcessName.Equals("Spotify",StringComparison.OrdinalIgnoreCase)||p.ProcessName.Equals("Hearthstone",StringComparison.OrdinalIgnoreCase)||p.Id==Process.GetCurrentProcess().Id))using(process){for(int role=0;role<3;role++){try{report.Add(new{Pid=process.Id,Name=process.ProcessName,Role=role,Result=policy.GetRaw(process.Id,role)});}catch(Exception ex){report.Add(new{Pid=process.Id,Name=process.ProcessName,Role=role,Error=ex.GetType().Name+": "+ex.Message,HResult="0x"+ex.HResult.ToString("X8")});}}}
        File.WriteAllText(args[0],new JavaScriptSerializer().Serialize(new{Policy=report,Sessions=Audio.Sessions()}));
    }}
}
