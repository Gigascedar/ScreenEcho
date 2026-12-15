using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Web.Script.Serialization;
using ScreenEcho;
class LiveAppRouteTest {
    [STAThread] static int Main(string[] args){try{return Run(args);}catch(Exception ex){File.WriteAllText(args[0]+".error.txt",ex.GetType().Name+" 0x"+ex.HResult.ToString("X8")+" "+ex.Message);return 2;}}
    static int Run(string[] args){var report=new List<object>();var json=new JavaScriptSerializer();bool allRestored=true;
        using(var policy=new AudioPolicy()) {string formats=Audio.FormatFingerprint(),global=Audio.DefaultId();foreach(string app in new[]{"Spotify","Hearthstone"}){
            var ids=Process.GetProcessesByName(app).Select(p=>{int id=p.Id;p.Dispose();return id;}).ToList();var sessions=Audio.Sessions().Where(s=>ids.Contains(s.Pid)&&s.State!=2).ToList();var skipped=new List<int>();
            var candidates=PolicyCandidates.Read(ids,new[]{0,1,2},policy.GetRaw,delegate(int pid,Exception ex){skipped.Add(pid);});
            if(candidates.Count==0){report.Add(new{App=app,Result="No routable process",Skipped=skipped});continue;}
            string source=sessions.FirstOrDefault(s=>s.State==1)!=null?sessions.First(s=>s.State==1).EndpointId:global;var target=Audio.Endpoints().First(e=>e.Id!=source);bool wasActive=sessions.Any(s=>s.State==1),readback=false,migrated=false,restored=false;string error=null;
            File.WriteAllText(args[0]+".rollback.json",json.Serialize(new{App=app,Originals=candidates.Select(c=>new{c.Pid,Roles=c.Original.Select(r=>new{Role=r.Key,Value=r.Value}).ToArray()}).ToArray()}));
            try{foreach(var c in candidates)foreach(int role in new[]{0,1,2})policy.Set(c.Pid,role,target.Id);
                readback=candidates.All(c=>new[]{0,1,2}.All(role=>policy.GetRaw(c.Pid,role)==AudioPolicy.Pack(target.Id)));
                if(wasActive){long until=Native.Milliseconds+2500;while(Native.Milliseconds<until){var current=Audio.Sessions().Where(s=>ids.Contains(s.Pid)&&s.State==1).ToList();if(current.Count>0&&current.All(s=>s.EndpointId==target.Id)){migrated=true;break;}Thread.Sleep(60);}}
            }catch(Exception ex){error=ex.GetType().Name+" 0x"+ex.HResult.ToString("X8")+" "+ex.Message;}
            finally{try{foreach(var c in candidates)foreach(int role in new[]{0,1,2})policy.SetRaw(c.Pid,role,c.Original[role]);restored=candidates.All(c=>new[]{0,1,2}.All(role=>policy.GetRaw(c.Pid,role)==c.Original[role]));if(restored)File.WriteAllText(args[0]+".rollback.json","[]");}catch(Exception ex){error=(error??"")+" Restore: "+ex;allRestored=false;}}
            report.Add(new{App=app,AudioProcessIds=candidates.Select(c=>c.Pid).ToArray(),SkippedUnregisteredProcesses=skipped,WasPlaying=wasActive,PolicyReadback=readback,ActiveSessionMigrated=migrated,OriginalPolicyRestored=restored,Target=target.Name,Error=error});if(!restored){allRestored=false;break;}
        }
        File.WriteAllText(args[0],json.Serialize(new{Apps=report,SystemDefaultUnchanged=Audio.DefaultId()==global,DeviceFormatsUnchanged=Audio.FormatFingerprint()==formats,Note="短暂路由验证后恢复全部原始角色。暂停播放的应用仅验证策略写入与恢复，不声称验证听感切换。"}));return allRestored?0:1;}
    }
}
