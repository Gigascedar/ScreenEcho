using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;
using System.IO;
using System.Web.Script.Serialization;
using ScreenEcho;
class PerfProbe {
    [STAThread] static void Main(string[] a){
        Store.Write("settings.json",new Settings());Store.Write("recovery.json",new List<Recovery>());
        using(var engine=new RoutingEngine()){
            int frames=0;engine.Changed+=s=>Interlocked.Increment(ref frames);
            var results=new List<object>();var proc=Process.GetCurrentProcess();
            foreach(bool visible in new[]{true,false}){
                engine.SetMixerVisible(visible);Thread.Sleep(2000);
                proc.Refresh();double cpu=proc.TotalProcessorTime.TotalMilliseconds;int prior=frames;var sw=Stopwatch.StartNew();Thread.Sleep(10000);sw.Stop();proc.Refresh();
                double used=proc.TotalProcessorTime.TotalMilliseconds-cpu;
                results.Add(new{MixerVisible=visible,ElapsedMs=sw.ElapsedMilliseconds,CpuMs=used,CpuOneCorePercent=used/sw.ElapsedMilliseconds*100,MachinePercent=used/sw.ElapsedMilliseconds*100/Environment.ProcessorCount,WorkingSetMiB=proc.WorkingSet64/1048576.0,Published=frames-prior});
            }
            File.WriteAllText(a[0],new JavaScriptSerializer().Serialize(results));
        }
    }
}