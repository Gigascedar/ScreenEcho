using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace ScreenEcho {
    public sealed class Endpoint {
        public string Id, Name, Format; public string FormatDisplay; public bool DefaultMultimedia, DefaultCommunications;
        public override string ToString() { return Name; }
    }
    public sealed class AudioSession { public int Pid, State; public string EndpointId, InstanceId, Path, Name; public bool VolumeAvailable, MeterAvailable, Muted; public float Volume, Peak; }
    public static class Com {
        public static T Method<T>(IntPtr instance,int slot) where T:class { return Marshal.GetDelegateForFunctionPointer(Marshal.ReadIntPtr(Marshal.ReadIntPtr(instance),slot*IntPtr.Size),typeof(T)) as T; }
        public static void Check(int hr) { if(hr<0) Marshal.ThrowExceptionForHR(hr); }
        public static void Release(IntPtr p) { if(p!=IntPtr.Zero) Marshal.Release(p); }
        [DllImport("ole32.dll")] public static extern int CoCreateInstance(ref Guid cls,IntPtr outer,uint context,ref Guid iid,out IntPtr instance);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] public delegate int Count(IntPtr self,out uint count);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] public delegate int Item(IntPtr self,uint index,out IntPtr item);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] public delegate int Pointer(IntPtr self,out IntPtr value);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] public delegate int State(IntPtr self,out int value);
    }
    public static partial class Audio {
        [StructLayout(LayoutKind.Sequential)] struct PropertyKey { public Guid fmt; public uint pid; public PropertyKey(string f,uint p){fmt=new Guid(f);pid=p;} }
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int EnumEndpoints(IntPtr self,int flow,uint mask,out IntPtr collection);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int DefaultEndpoint(IntPtr self,int flow,int role,out IntPtr device);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int OpenStore(IntPtr self,uint mode,out IntPtr store);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int GetProperty(IntPtr self,ref PropertyKey key,IntPtr value);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int Activate(IntPtr self,ref Guid iid,uint context,IntPtr args,out IntPtr obj);
        [DllImport("ole32.dll")] static extern int PropVariantClear(IntPtr variant);
        static IntPtr Enumerator() { Guid cls=new Guid("BCDE0395-E52F-467C-8E3D-C4579291692E"),iid=new Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"); IntPtr p;Com.Check(Com.CoCreateInstance(ref cls,IntPtr.Zero,23,ref iid,out p));return p; }
        static string Id(IntPtr device) { IntPtr p;Com.Check(Com.Method<Com.Pointer>(device,5)(device,out p));try{return Marshal.PtrToStringUni(p);}finally{Marshal.FreeCoTaskMem(p);} }
        static string Name(IntPtr device) {
            IntPtr store=IntPtr.Zero, pv=Marshal.AllocCoTaskMem(24);
            for(int i=0;i<24;i++) Marshal.WriteByte(pv,i,0);
            try {Com.Check(Com.Method<OpenStore>(device,4)(device,0,out store));var key=new PropertyKey("a45c254e-df1c-4efd-8020-67d146a850e0",14);Com.Check(Com.Method<GetProperty>(store,5)(store,ref key,pv));return Marshal.ReadInt16(pv)==31?Marshal.PtrToStringUni(Marshal.ReadIntPtr(pv,8)):Id(device);}
            finally{PropVariantClear(pv);Marshal.FreeCoTaskMem(pv);Com.Release(store);}
        }
        public static string DefaultId() { IntPtr e=Enumerator(),d=IntPtr.Zero;try{Com.Check(Com.Method<DefaultEndpoint>(e,4)(e,0,1,out d));return Id(d);}finally{Com.Release(d);Com.Release(e);} }
        public static List<Endpoint> Endpoints() {
            var result=new List<Endpoint>(); string ordinary=DefaultIdForRole(1),communications=DefaultIdForRole(2); VisitDevices(delegate(IntPtr d){string format=null;try{format=ReadFormat(d);}catch(COMException){}catch(InvalidOperationException){}string id=Id(d);result.Add(new Endpoint{Id=id,Name=Name(d),Format=format,FormatDisplay=FormatLabel(format),DefaultMultimedia=id==ordinary,DefaultCommunications=id==communications}); });return result;
        }
        static string ReadFormat(IntPtr device){
            IntPtr store=IntPtr.Zero,pv=Marshal.AllocCoTaskMem(24);for(int i=0;i<24;i++)Marshal.WriteByte(pv,i,0);
            try{Com.Check(Com.Method<OpenStore>(device,4)(device,0,out store));var key=new PropertyKey("f19f064d-082c-4e27-bc73-6882a1bb8e4c",0);Com.Check(Com.Method<GetProperty>(store,5)(store,ref key,pv));
                if(Marshal.ReadInt16(pv)!=65)throw new InvalidOperationException("设备未提供格式 blob");int length=Marshal.ReadInt32(pv,8);if(length<0||length>65536)throw new InvalidOperationException("设备格式长度无效");var bytes=new byte[length];Marshal.Copy(Marshal.ReadIntPtr(pv,16),bytes,0,length);return Convert.ToBase64String(bytes);
            }finally{PropVariantClear(pv);Marshal.FreeCoTaskMem(pv);Com.Release(store);}
        }
        public static string FormatFingerprint() {
            var formats=new List<string>();
            VisitDevices(delegate(IntPtr d){formats.Add(Id(d)+":"+ReadFormat(d));});formats.Sort(StringComparer.Ordinal);return string.Join("|",formats);
        }
        static void VisitDevices(Action<IntPtr> action) {
            IntPtr e=Enumerator(),c=IntPtr.Zero;try {Com.Check(Com.Method<EnumEndpoints>(e,3)(e,0,1,out c));uint n;Com.Check(Com.Method<Com.Count>(c,3)(c,out n));
                for(uint i=0;i<n;i++){IntPtr d=IntPtr.Zero;try{Com.Check(Com.Method<Com.Item>(c,4)(c,i,out d));action(d);}finally{Com.Release(d);}}
            }finally{Com.Release(c);Com.Release(e);}
        }
        public static bool TransientDeviceError(Exception ex){return ex.HResult==unchecked((int)0x88890004)||ex.HResult==unchecked((int)0x88890010)||ex.HResult==unchecked((int)0x80070490)||ex.HResult==unchecked((int)0x800706BA);}
        public static List<AudioSession> Sessions(Action<string,Exception> unavailable=null,bool includeLevels=false,bool includeMeters=true) {
            var result=new List<AudioSession>();
            VisitDevices(delegate(IntPtr d){
                IntPtr manager=IntPtr.Zero,en=IntPtr.Zero;
                try {
                    var iid=new Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F");Com.Check(Com.Method<Activate>(d,3)(d,ref iid,23,IntPtr.Zero,out manager));
                    Com.Check(Com.Method<Com.Pointer>(manager,5)(manager,out en));uint n;Com.Check(Com.Method<Com.Count>(en,3)(en,out n));
                    string id=Id(d);
                    for(uint i=0;i<n;i++) {IntPtr s=IntPtr.Zero,s2=IntPtr.Zero;try {
                        Com.Check(Com.Method<Com.Item>(en,4)(en,i,out s));var g=new Guid("bfb7ff88-7239-4fc9-8fa2-07c950be9c6d");Com.Check(Marshal.QueryInterface(s,ref g,out s2));
                        uint pid;int state;Com.Check(Com.Method<Com.Count>(s2,14)(s2,out pid));Com.Check(Com.Method<Com.State>(s2,3)(s2,out state));
                        if(pid!=0){IntPtr instance=IntPtr.Zero;string identity;try{Com.Check(Com.Method<Com.Pointer>(s2,13)(s2,out instance));identity=Marshal.PtrToStringUni(instance);}finally{if(instance!=IntPtr.Zero)Marshal.FreeCoTaskMem(instance);}var item=new AudioSession{Pid=(int)pid,State=state,EndpointId=id,InstanceId=identity};if(includeLevels&&state!=2)QuerySessionLevels(s2,item,includeMeters);result.Add(item);}
                    }catch(Exception ex){if(!TransientDeviceError(ex))throw;if(unavailable!=null)unavailable(id,ex);}finally{Com.Release(s2);Com.Release(s);} }
                }catch(Exception ex){if(!TransientDeviceError(ex))throw;if(unavailable!=null)unavailable(Id(d),ex);}finally{Com.Release(en);Com.Release(manager);}
            });return result;
        }
    }
    // Undocumented Windows policy ABI, independently implemented using the interface
    // identifiers / slot layout documented by EarTrumpet. See THIRD-PARTY-NOTICES.
    public sealed class AudioPolicy:IDisposable {
        IntPtr factory; bool initialized;
        public string Variant;
        [DllImport("combase.dll")] static extern int RoInitialize(uint type);
        [DllImport("combase.dll")] static extern void RoUninitialize();
        [DllImport("combase.dll")] static extern int WindowsCreateString([MarshalAs(UnmanagedType.LPWStr)] string value,uint length,out IntPtr result);
        [DllImport("combase.dll")] static extern int WindowsDeleteString(IntPtr value);
        [DllImport("combase.dll")] static extern IntPtr WindowsGetStringRawBuffer(IntPtr value,out uint length);
        [DllImport("combase.dll")] static extern int RoGetActivationFactory(IntPtr name,ref Guid iid,out IntPtr factory);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int SetEndpoint(IntPtr self,uint pid,int flow,int role,IntPtr id);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int GetEndpoint(IntPtr self,uint pid,int flow,int role,out IntPtr id);
        public AudioPolicy() {
            int hr=RoInitialize(0); if(hr>=0) initialized=true;else if(hr!=unchecked((int)0x80010106))Com.Check(hr);
            IntPtr name=StringHandle("Windows.Media.Internal.AudioPolicyConfig");
            try {
                foreach(string version in new[]{"ab3d4648-e242-459f-b02f-541c70306324","2a59116d-6c4f-45e0-a74f-707e3fef9258"}) {
                    Guid iid=new Guid(version);hr=RoGetActivationFactory(name,ref iid,out factory);if(hr>=0){Variant=version;break;}
                }
                Com.Check(hr);
            }catch{Dispose();throw;}finally{WindowsDeleteString(name);}
        }
        static IntPtr StringHandle(string value){if(string.IsNullOrEmpty(value))return IntPtr.Zero;IntPtr h;Com.Check(WindowsCreateString(value,(uint)value.Length,out h));return h;}
        public string GetRaw(int pid,int role){IntPtr h=IntPtr.Zero;try{Com.Check(Com.Method<GetEndpoint>(factory,26)(factory,(uint)pid,0,role,out h));if(h==IntPtr.Zero)return "";uint n;IntPtr b=WindowsGetStringRawBuffer(h,out n);return Marshal.PtrToStringUni(b,(int)n)??"";}finally{if(h!=IntPtr.Zero)WindowsDeleteString(h);}}
        public void SetRaw(int pid,int role,string raw){IntPtr h=StringHandle(raw);try{Com.Check(Com.Method<SetEndpoint>(factory,25)(factory,(uint)pid,0,role,h));}finally{if(h!=IntPtr.Zero)WindowsDeleteString(h);}}
        public static string Pack(string id){return string.IsNullOrEmpty(id)?"":@"\\?\SWD#MMDEVAPI#"+id+"#{e6327cad-dcec-4949-ae8a-991e976a79d2}";}
        public void Set(int pid,int role,string endpoint){SetRaw(pid,role,Pack(endpoint));}
        public void Dispose(){Com.Release(factory);factory=IntPtr.Zero;if(initialized){RoUninitialize();initialized=false;}}
    }
}
