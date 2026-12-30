using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;

namespace ScreenEcho {
    public sealed class FocusRecovery {
        public string EndpointId,InstanceId,Path; public int Pid; public float Original,Applied;
    }
    public sealed partial class RoutingEngine {
        string focusPath; float focusFactor=.35f; HashSet<string> focusScope;
        List<FocusRecovery> focusRecovery=new List<FocusRecovery>();
        readonly HashSet<string> focusReleased=new HashSet<string>(StringComparer.Ordinal);
        bool policyVisible,focusRecoveryPending;
        readonly Dictionary<string,string> sessionPaths=new Dictionary<string,string>(StringComparer.Ordinal);readonly Dictionary<string,long> policyRetry=new Dictionary<string,long>();
        static string VolumeKey(string endpoint,string instance,int pid){return endpoint+"|"+instance+"|"+pid;}
        static string VolumeKey(AudioSession s){return VolumeKey(s.EndpointId,s.InstanceId,s.Pid);}
        static string VolumeKey(FocusRecovery s){return VolumeKey(s.EndpointId,s.InstanceId,s.Pid);}
        static bool Near(float a,float b){return Math.Abs(a-b)<.015f;}
        static float SafeCap(float v){return Audio.ClampVolume(v);}
        bool SessionPolicyNeeded(){return policyVisible||!string.IsNullOrEmpty(focusPath)||focusRecoveryPending||settings.AppLimits.Count>0;}
        bool DevicePolicyNeeded(){return settings.DeviceLimits.Count>0;}
        public void SetPolicyVisible(bool value){Post(delegate{if(policyVisible==value)return;policyVisible=value;nextSessions=nextMix=nextPublish=0;});}
        public void SetAppLimit(string path,float? limit){Post(delegate{
            if(string.IsNullOrWhiteSpace(path))return;if(limit.HasValue&&limit.Value<1)settings.AppLimits[path]=SafeCap(limit.Value);else settings.AppLimits.Remove(path);
            Save();nextSessions=nextPublish=0;Publish();
        });}
        public void SetDeviceLimit(string id,float? limit){Post(delegate{
            if(string.IsNullOrWhiteSpace(id))return;if(limit.HasValue&&limit.Value<1)settings.DeviceLimits[id]=SafeCap(limit.Value);else settings.DeviceLimits.Remove(id);
            Save();nextMix=nextPublish=0;Publish();
        });}
        float AppCap(string path){float cap;return !string.IsNullOrEmpty(path)&&settings.AppLimits.TryGetValue(path,out cap)?SafeCap(cap):1f;}
        float DeviceCap(string id){float cap;return !string.IsNullOrEmpty(id)&&settings.DeviceLimits.TryGetValue(id,out cap)?SafeCap(cap):1f;}
        public void StartFocus(string path,float factor,string[] onlyBackgroundPaths=null){Post(delegate{
            if(string.IsNullOrWhiteSpace(path))return; if(!string.IsNullOrEmpty(focusPath)||focusRecoveryPending){EndFocusCore();}
            if(focusRecoveryPending){Log("上次聚焦恢复尚未完成，请稍后再试。");Publish();return;}
            focusPath=path;focusScope=onlyBackgroundPaths==null?null:new HashSet<string>(onlyBackgroundPaths,StringComparer.OrdinalIgnoreCase);focusFactor=Math.Max(.1f,Math.Min(.9f,SafeCap(factor)));focusReleased.Clear();nextSessions=nextPublish=0;Log("已开启临时音频聚焦："+System.IO.Path.GetFileName(path));Publish();
        });}
        public void StopFocus(){Post(delegate{EndFocusCore();nextSessions=nextPublish=0;Publish();});}
        void LoadVolumePolicy(){
            settings.AppLimits=new Dictionary<string,float>(settings.AppLimits??new Dictionary<string,float>(),StringComparer.OrdinalIgnoreCase);
            settings.DeviceLimits=new Dictionary<string,float>(settings.DeviceLimits??new Dictionary<string,float>(),StringComparer.OrdinalIgnoreCase);
            foreach(var key in settings.AppLimits.Where(p=>float.IsNaN(p.Value)||float.IsInfinity(p.Value)||p.Value<0||p.Value>=1).Select(p=>p.Key).ToList())settings.AppLimits.Remove(key);
            foreach(var key in settings.DeviceLimits.Where(p=>float.IsNaN(p.Value)||float.IsInfinity(p.Value)||p.Value<0||p.Value>=1).Select(p=>p.Key).ToList())settings.DeviceLimits.Remove(key);
            try{focusRecovery=Store.Read("focus-recovery.json",new List<FocusRecovery>())??new List<FocusRecovery>();focusRecoveryPending=focusRecovery.Count>0;}catch(Exception ex){Store.Log("聚焦恢复记录无法读取："+ex.Message);}
        }
        void SaveFocus(){Store.Write("focus-recovery.json",focusRecovery);}
        void EnrichSessions(List<AudioSession> current){
            var used=new HashSet<string>(StringComparer.Ordinal);
            var pidPaths=new Dictionary<int,string>();
            foreach(var s in current){
                string key=VolumeKey(s),path;used.Add(key);
                if(!sessionPaths.TryGetValue(key,out path)||path==null){
                    if(!pidPaths.TryGetValue(s.Pid,out path)){path=Native.ProcessPath(s.Pid);pidPaths[s.Pid]=path;}
                    if(path!=null)sessionPaths[key]=path;
                }
                s.Path=path;s.Name=path==null?"PID "+s.Pid:System.IO.Path.GetFileNameWithoutExtension(path);
            }
            foreach(string k in sessionPaths.Keys.Where(k=>!used.Contains(k)).ToList())sessionPaths.Remove(k);foreach(string k in policyRetry.Where(p=>p.Value<Native.Milliseconds-10000).Select(p=>p.Key).ToList())policyRetry.Remove(k);
        }
        void UserSessionVolume(string endpoint,string instance,int pid,ref float? volume){
            if(!volume.HasValue)return;
            var s=sessions.FirstOrDefault(x=>x.EndpointId==endpoint&&x.Pid==pid&&x.InstanceId==instance);
            string path=s==null?Native.ProcessPath(pid):s.Path;volume=Math.Min(SafeCap(volume.Value),AppCap(path));

        }
        void UserSessionVolumeApplied(string endpoint,string instance,int pid,float? volume){
            if(!volume.HasValue||string.IsNullOrEmpty(focusPath))return;
            string key=VolumeKey(endpoint,instance,pid);focusReleased.Add(key);if(focusRecovery.RemoveAll(r=>VolumeKey(r)==key)>0)SaveFocus();
        }
        bool RetryPolicy(string key){long until;return !policyRetry.TryGetValue(key,out until)||Native.Milliseconds>=until;}
        void DelayPolicy(string key,string message){policyRetry[key]=Native.Milliseconds+5000;Log(message);}
        void ApplyDeviceCaps(Action<string,float?,bool?> write=null){if(write==null)write=Audio.ChangeEndpointLevel;
            foreach(var l in levels){float cap=DeviceCap(l.Id);if(l.VolumeAvailable&&l.Volume>cap+.001f&&RetryPolicy("d|"+l.Id)){
                try{write(l.Id,cap,null);l.Volume=cap;}catch(Exception ex){DelayPolicy("d|"+l.Id,"设备音量限制暂不可用："+ex.Message);}
            }}
        }
        void WriteSession(AudioSession s,float target){
            Audio.ChangeSessionLevel(s.EndpointId,s.InstanceId,s.Pid,target,null);s.Volume=target;
        }
        void ApplySessionPolicies(bool incomplete=false){
            if(focusRecoveryPending&&string.IsNullOrEmpty(focusPath)){RestoreFocusRecords(sessions,incomplete);return;}
            foreach(var s in sessions){
                if(s.State==2||!s.VolumeAvailable||string.IsNullOrEmpty(s.Path)||string.IsNullOrEmpty(s.InstanceId))continue;
                string key=VolumeKey(s);if(!RetryPolicy(key))continue;var record=focusRecovery.FirstOrDefault(r=>VolumeKey(r)==key);
                // A manual external mixer adjustment takes precedence over ducking.
                if(record!=null&&!Near(s.Volume,record.Applied)){focusRecovery.Remove(record);focusReleased.Add(key);SaveFocus();record=null;}
                float cap=AppCap(s.Path);
                if(s.Volume>cap+.001f){
                    float last=record==null?0:record.Applied;try{if(record!=null){record.Applied=cap;SaveFocus();}WriteSession(s,cap);}catch(Exception ex){if(record!=null){record.Applied=last;try{SaveFocus();}catch{}}DelayPolicy(key,"应用音量限制暂不可用："+ex.Message);continue;}
                }
                if(string.IsNullOrEmpty(focusPath)||s.State!=1||Same(s.Path,focusPath)||(focusScope!=null&&!focusScope.Contains(s.Path))||focusReleased.Contains(key)||record!=null||s.Pid==Process.GetCurrentProcess().Id)continue;
                // Only decrease, never unmute or raise an application.
                float target=Math.Min(s.Volume*focusFactor,cap);if(s.Volume-target<.005f)continue;
                var entry=new FocusRecovery{EndpointId=s.EndpointId,InstanceId=s.InstanceId,Pid=s.Pid,Path=s.Path,Original=s.Volume,Applied=target};
                try{focusRecovery.Add(entry);SaveFocus();WriteSession(s,target);}catch(Exception ex){focusRecovery.Remove(entry);try{SaveFocus();}catch{}DelayPolicy(key,"应用聚焦暂不可用："+ex.Message);}
            }
        }
        void RestoreFocusRecords(List<AudioSession> current,bool incomplete=false){
            foreach(var rec in focusRecovery.ToList()){
                var s=current.FirstOrDefault(x=>VolumeKey(x)==VolumeKey(rec)&&Same(x.Path,rec.Path)&&x.State!=2);
                // Never restore into a new/unverified session or overwrite a user change.
                if(s==null){if(!incomplete)focusRecovery.Remove(rec);continue;}
                if(!s.VolumeAvailable||!RetryPolicy("r|"+VolumeKey(rec)))continue;
                if(!Near(s.Volume,rec.Applied)){focusRecovery.Remove(rec);continue;}
                try{WriteSession(s,Math.Min(SafeCap(rec.Original),AppCap(rec.Path)));focusRecovery.Remove(rec);}catch(Exception ex){DelayPolicy("r|"+VolumeKey(rec),"聚焦音量暂未恢复："+ex.Message);}
            }
            SaveFocus();focusRecoveryPending=focusRecovery.Count>0;
        }
        void EndFocusCore(){
            bool had=!string.IsNullOrEmpty(focusPath)||focusRecovery.Count>0;focusPath=null;focusScope=null;focusReleased.Clear();
            if(focusRecovery.Count>0){focusRecoveryPending=true;try{bool incomplete=false;var current=Audio.Sessions(delegate(string id,Exception ex){incomplete=true;},true,false);EnrichSessions(current);RestoreFocusRecords(current,incomplete);sessions=current;}catch(Exception ex){Log("聚焦恢复暂不可用："+ex.Message);}}
            if(had)Log(focusRecoveryPending?"聚焦已结束，等待部分音量恢复。":"聚焦已结束，未覆盖手动调整的音量。");
        }
    }
}
