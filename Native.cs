using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

namespace ScreenEcho {
    public sealed class MonitorInfo {
        public string Id, Name, Device;
        public Rectangle Bounds;
        public override string ToString() { return Name; }
    }
    public sealed class WindowInfo {
        public IntPtr Handle;
        public int Pid;
        public string Path, Title;
        public override string ToString() { return System.IO.Path.GetFileNameWithoutExtension(Path) + " — " + Title; }
    }
    public static class Native {
        public delegate void WinEventProc(IntPtr hook,uint eventType,IntPtr hwnd,int objectId,int childId,uint thread,uint time);
        [DllImport("user32.dll")] public static extern IntPtr SetWinEventHook(uint first,uint last,IntPtr module,WinEventProc callback,uint process,uint thread,uint flags);
        [DllImport("user32.dll")] public static extern bool UnhookWinEvent(IntPtr hook);
        public static int WindowPid(IntPtr hwnd){uint pid;GetWindowThreadProcessId(hwnd,out pid);return (int)pid;}
        public static long Milliseconds {get{return Stopwatch.GetTimestamp()*1000/Stopwatch.Frequency;}}
        public delegate bool EnumProc(IntPtr hwnd, IntPtr state);
        [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc callback, IntPtr state);
        [DllImport("user32.dll")] public static extern bool IsWindow(IntPtr hwnd);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr hwnd);
        [DllImport("user32.dll")] public static extern bool IsIconic(IntPtr hwnd);
        [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr hwnd, uint cmd);
        [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr hwnd, int index);
        [DllImport("user32.dll", CharSet=CharSet.Unicode)] static extern int GetWindowText(IntPtr hwnd, StringBuilder text, int size);
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr hwnd, out Rect rect);
        [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr hwnd, int attribute, out int value, int size);
        [DllImport("kernel32.dll")] static extern IntPtr OpenProcess(uint access, bool inherit, uint pid);
        [DllImport("kernel32.dll", CharSet=CharSet.Unicode)] static extern bool QueryFullProcessImageName(IntPtr process, uint flags, StringBuilder name, ref uint size);
        [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr handle);
        [DllImport("user32.dll", CharSet=CharSet.Unicode)] static extern bool EnumDisplayDevices(string name, uint index, ref DisplayDevice device, uint flags);
        [StructLayout(LayoutKind.Sequential)] struct Rect { public int Left, Top, Right, Bottom; }
        [StructLayout(LayoutKind.Sequential, CharSet=CharSet.Unicode)] struct DisplayDevice {
            public int cb;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst=32)] public string DeviceName;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst=128)] public string DeviceString;
            public uint StateFlags;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst=128)] public string DeviceID;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst=128)] public string DeviceKey;
        }
        public static string ProcessPath(int pid) {
            IntPtr h = OpenProcess(0x1000, false, (uint)pid);
            if (h == IntPtr.Zero) return null;
            try { uint n=2048; var b=new StringBuilder((int)n); return QueryFullProcessImageName(h,0,b,ref n) ? b.ToString() : null; }
            finally { CloseHandle(h); }
        }
        public static List<int> ProcessIds(string path) {
            var ids=new List<int>();
            foreach(var p in Process.GetProcesses()) { try { if(string.Equals(ProcessPath(p.Id),path,StringComparison.OrdinalIgnoreCase)) ids.Add(p.Id); } catch {} finally { p.Dispose(); } }
            return ids;
        }
        public static Dictionary<string,List<int>> ProcessGroups(IEnumerable<string> paths) {
            var groups=new Dictionary<string,List<int>>(StringComparer.OrdinalIgnoreCase);
            foreach(var path in paths)if(!groups.ContainsKey(path))groups[path]=new List<int>();
            foreach(var p in Process.GetProcesses()) {try{string path=ProcessPath(p.Id);List<int> ids;if(path!=null&&groups.TryGetValue(path,out ids))ids.Add(p.Id);}catch{}finally{p.Dispose();}}
            return groups;
        }
        public static List<WindowInfo> Windows() {
            var list=new List<WindowInfo>();
            EnumWindows(delegate(IntPtr h, IntPtr unused) {
                if(!IsWindowVisible(h) || GetWindow(h,4)!=IntPtr.Zero || (GetWindowLong(h,-20)&0x80)!=0) return true;
                int cloaked; if(DwmGetWindowAttribute(h,14,out cloaked,4)==0 && cloaked!=0) return true;
                var b=new StringBuilder(512); if(GetWindowText(h,b,b.Capacity)==0) return true;
                uint pid; GetWindowThreadProcessId(h,out pid);
                if(pid==Process.GetCurrentProcess().Id) return true;
                string path=ProcessPath((int)pid); if(path==null) return true;
                list.Add(new WindowInfo { Handle=h, Pid=(int)pid, Path=path, Title=b.ToString() }); return true;
            },IntPtr.Zero);
            return list;
        }
        public static List<MonitorInfo> Monitors() {
            var list=new List<MonitorInfo>();
            foreach(var s in Screen.AllScreens) {
                var d=new DisplayDevice(); d.cb=Marshal.SizeOf(d);
                bool found=EnumDisplayDevices(s.DeviceName,0,ref d,1);
                list.Add(new MonitorInfo { Id=found && !string.IsNullOrEmpty(d.DeviceID)?d.DeviceID:s.DeviceName, Device=s.DeviceName,
                    Name=s.DeviceName.Replace("\\\\.\\","")+" · "+(found?d.DeviceString:"显示器")+(s.Primary?"（主屏）":""), Bounds=s.Bounds });
            }
            return list.OrderBy(m=>m.Bounds.Left).ThenBy(m=>m.Bounds.Top).ToList();
        }
        public static MonitorInfo MonitorFor(IntPtr hwnd, List<MonitorInfo> monitors) {
            Rect r; if(!GetWindowRect(hwnd,out r)) return null;
            return LargestIntersection(Rectangle.FromLTRB(r.Left,r.Top,r.Right,r.Bottom),monitors);
        }
        public static WindowInfo ChooseWindow(IntPtr bound,List<WindowInfo> ordered,bool boundAlive) {
            var existing=ordered.FirstOrDefault(w=>w.Handle==bound);
            return existing??(boundAlive?null:ordered.FirstOrDefault());
        }
        public static MonitorInfo LargestIntersection(Rectangle window, List<MonitorInfo> monitors) {
            long best=0; MonitorInfo result=null;
            foreach(var m in monitors) { Rectangle r=Rectangle.Intersect(window,m.Bounds); long area=(long)Math.Max(0,r.Width)*Math.Max(0,r.Height); if(area>best) {best=area;result=m;} }
            return result;
        }
    }
    public sealed class Settler {
        string candidate; long since;
        public long Since {get{return since;}}
        public void Reset(){candidate=null;since=0;}
        public bool Ready(string value,long now,int delay) {if(value!=candidate){candidate=value;since=now;}return now-since>=delay;}
    }
}
