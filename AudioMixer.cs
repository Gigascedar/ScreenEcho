using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading;

namespace ScreenEcho {
    public sealed class EndpointLevel {
        public string Id; public bool VolumeAvailable, MeterAvailable, Muted;
        public float Volume, Peak;
    }
    public static partial class Audio {
        static readonly Guid EndpointVolumeIid=new Guid("5CDF2C82-841E-4546-9722-0CF74078229A");
        static readonly Guid SessionVolumeIid=new Guid("87CE5498-68D6-44E5-9215-6DA47EF883D8");
        static readonly Guid MeterIid=new Guid("C02216F6-8C67-4B5B-9D00-D008E73E0064");
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int GetFloat(IntPtr self,out float value);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int SetFloat(IntPtr self,float value,IntPtr eventContext);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int SetBool(IntPtr self,int value,IntPtr eventContext);
        public static float ClampVolume(float v) {if(float.IsNaN(v)||float.IsInfinity(v))throw new ArgumentOutOfRangeException("volume"); return Math.Max(0f,Math.Min(1f,v));}
        static IntPtr ActivateInterface(IntPtr device,Guid iid){IntPtr p;Com.Check(Com.Method<Activate>(device,3)(device,ref iid,23,IntPtr.Zero,out p));return p;}
        static IntPtr Query(IntPtr source,Guid iid){IntPtr p;Com.Check(Marshal.QueryInterface(source,ref iid,out p));return p;}
        static bool Level(IntPtr p,int volumeSlot,int muteSlot,out float volume,out bool mute){
            volume=0;mute=false;int m;
            Com.Check(Com.Method<GetFloat>(p,volumeSlot)(p,out volume));Com.Check(Com.Method<Com.State>(p,muteSlot)(p,out m));
            volume=ClampVolume(volume);mute=m!=0;return true;
        }
        static float Peak(IntPtr p){float v;Com.Check(Com.Method<GetFloat>(p,3)(p,out v));return ClampVolume(v);}
        static void QuerySessionLevels(IntPtr s,AudioSession item,bool includeMeters){
            IntPtr volume=IntPtr.Zero,meter=IntPtr.Zero;
            try{volume=Query(s,SessionVolumeIid);item.VolumeAvailable=Level(volume,4,6,out item.Volume,out item.Muted);}catch(COMException){}catch(InvalidOperationException){}finally{Com.Release(volume);}
            if(!includeMeters)return;try{meter=Query(s,MeterIid);item.Peak=Peak(meter);item.MeterAvailable=true;}catch(COMException){}catch(InvalidOperationException){}finally{Com.Release(meter);}
        }
        public static List<EndpointLevel> EndpointLevels(bool includeMeters=true){
            var result=new List<EndpointLevel>();
            VisitDevices(delegate(IntPtr device){
                var x=new EndpointLevel{Id=Id(device)}; IntPtr v=IntPtr.Zero,m=IntPtr.Zero;
                try{v=ActivateInterface(device,EndpointVolumeIid);x.VolumeAvailable=Level(v,9,15,out x.Volume,out x.Muted);}catch(COMException){}catch(InvalidOperationException){}finally{Com.Release(v);}
                if(includeMeters)try{m=ActivateInterface(device,MeterIid);x.Peak=Peak(m);x.MeterAvailable=true;}catch(COMException){}catch(InvalidOperationException){}finally{Com.Release(m);}
                result.Add(x);
            });return result;
        }
        public static void ChangeEndpointLevel(string id,float? volume,bool? mute){
            if(string.IsNullOrEmpty(id))throw new ArgumentException("未选择设备");
            if(volume.HasValue)volume=ClampVolume(volume.Value);
            bool found=false;
            VisitDevices(delegate(IntPtr device){if(found||!string.Equals(Id(device),id,StringComparison.OrdinalIgnoreCase))return;
                IntPtr p=IntPtr.Zero;try{p=ActivateInterface(device,EndpointVolumeIid);if(volume.HasValue)Com.Check(Com.Method<SetFloat>(p,7)(p,volume.Value,IntPtr.Zero));if(mute.HasValue)Com.Check(Com.Method<SetBool>(p,14)(p,mute.Value?1:0,IntPtr.Zero));found=true;}finally{Com.Release(p);}
            }); if(!found)throw new InvalidOperationException("输出设备已离线");
        }
        // Address by concrete endpoint + session instance + PID, never by display name.
        public static void ChangeSessionLevel(string endpoint,string instance,int pid,float? volume,bool? mute){
            if(string.IsNullOrEmpty(endpoint)||string.IsNullOrEmpty(instance)||pid<=0)throw new ArgumentException("无有效音频会话");
            if(volume.HasValue)volume=ClampVolume(volume.Value);
            bool found=false;
            VisitDevices(delegate(IntPtr device){if(found||!string.Equals(Id(device),endpoint,StringComparison.OrdinalIgnoreCase))return;
                IntPtr manager=IntPtr.Zero,en=IntPtr.Zero;
                try{manager=ActivateInterface(device,new Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F"));Com.Check(Com.Method<Com.Pointer>(manager,5)(manager,out en));uint count;Com.Check(Com.Method<Com.Count>(en,3)(en,out count));
                    for(uint i=0;i<count&&!found;i++){IntPtr s=IntPtr.Zero,s2=IntPtr.Zero,v=IntPtr.Zero,identity=IntPtr.Zero;
                        try{Com.Check(Com.Method<Com.Item>(en,4)(en,i,out s));s2=Query(s,new Guid("bfb7ff88-7239-4fc9-8fa2-07c950be9c6d"));uint actual;int state;Com.Check(Com.Method<Com.Count>(s2,14)(s2,out actual));Com.Check(Com.Method<Com.State>(s2,3)(s2,out state));if(actual!=(uint)pid||state==2)continue;
                            Com.Check(Com.Method<Com.Pointer>(s2,13)(s2,out identity));if(Marshal.PtrToStringUni(identity)!=instance)continue;
                            v=Query(s2,SessionVolumeIid);if(volume.HasValue)Com.Check(Com.Method<SetFloat>(v,3)(v,volume.Value,IntPtr.Zero));if(mute.HasValue)Com.Check(Com.Method<SetBool>(v,5)(v,mute.Value?1:0,IntPtr.Zero));found=true;
                        }finally{if(identity!=IntPtr.Zero)Marshal.FreeCoTaskMem(identity);Com.Release(v);Com.Release(s2);Com.Release(s);}
                    }
                }finally{Com.Release(en);Com.Release(manager);}
            });if(!found)throw new InvalidOperationException("音频会话已经结束或迁移，请重新选择");
        }
        // Playback uses the selected physical/virtual render endpoint directly, never
        // SetDefaultEndpoint or per-process policy. The test tone is generated locally.
        [DllImport("ole32.dll")] static extern int CoInitializeEx(IntPtr reserved,uint flags);
        [DllImport("ole32.dll")] static extern void CoUninitialize();
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int ClientInitialize(IntPtr self,int share,uint flags,long duration,long period,IntPtr format,ref Guid session);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int Service(IntPtr self,ref Guid iid,out IntPtr service);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int NoArgs(IntPtr self);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int RenderBuffer(IntPtr self,uint frames,out IntPtr data);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int ReleaseBuffer(IntPtr self,uint frames,uint flags);
        sealed class TestFormat {
            public int Rate,Channels,Block,Bits,ValidBits;public bool Float;
            public static TestFormat Read(IntPtr f){
                if(f==IntPtr.Zero)throw new InvalidOperationException("设备未返回混音格式");
                int tag=(ushort)Marshal.ReadInt16(f);var x=new TestFormat{Rate=Marshal.ReadInt32(f,4),Channels=(ushort)Marshal.ReadInt16(f,2),Block=(ushort)Marshal.ReadInt16(f,12),Bits=(ushort)Marshal.ReadInt16(f,14)};
                x.ValidBits=x.Bits;if(tag==65534){if((ushort)Marshal.ReadInt16(f,16)<22)throw new InvalidOperationException("设备混音格式扩展无效");int valid=(ushort)Marshal.ReadInt16(f,18);if(valid>0)x.ValidBits=valid;var sub=(Guid)Marshal.PtrToStructure(IntPtr.Add(f,24),typeof(Guid));if(sub==new Guid("00000003-0000-0010-8000-00AA00389B71"))tag=3;else if(sub==new Guid("00000001-0000-0010-8000-00AA00389B71"))tag=1;else tag=0;}
                x.Float=tag==3;if((tag!=1&&tag!=3)||x.Rate<8000||x.Rate>768000||x.Channels<1||x.Channels>64||x.Block!=x.Channels*(x.Bits/8)||x.ValidBits<1||x.ValidBits>x.Bits||(x.Float?x.Bits!=32:(x.Bits!=8&&x.Bits!=16&&x.Bits!=24&&x.Bits!=32)))throw new NotSupportedException("此设备的共享混音格式暂不支持试听");
                return x;
            }
            public byte[] Samples(int start,int frames,bool silent){
                byte[] bytes=new byte[checked(frames*Block)];int sampleBytes=Bits/8;
                for(int j=0;j<frames;j++){
                    double t=(start+j)/(double)Rate;double envelope=0;double local=t<.38?t:t-.49;
                    if(t<.38||(t>=.49&&t<.87))envelope=Math.Max(0,Math.Min(1,Math.Min(local/.025,(.38-local)/.045)));
                    // A fixed 880 Hz identification beep, two short pulses with fades.
                    double sample=silent?0:Math.Sin(2*Math.PI*880*t)*.075*envelope;
                    for(int c=0;c<Channels;c++){int p=j*Block+c*sampleBytes;if(Float){var b=BitConverter.GetBytes((float)sample);Buffer.BlockCopy(b,0,bytes,p,4);}
                        else if(Bits==8)bytes[p]=(byte)Math.Round(128+sample*127);
                        else{long v=(long)Math.Round(sample*((1L<<(ValidBits-1))-1));v<<=Bits-ValidBits;for(int i=0;i<sampleBytes;i++)bytes[p+i]=(byte)(v>>(i*8));}
                    }
                }return bytes;
            }
        }
        public static void PlayDeviceTest(string endpoint,bool silent,CancellationToken cancellation){
            if(string.IsNullOrEmpty(endpoint))throw new ArgumentException("未选择播放设备");
            int hr=CoInitializeEx(IntPtr.Zero,0);bool uninit=hr>=0;if(!uninit&&hr!=unchecked((int)0x80010106))Com.Check(hr);
            try{
                bool found=false;VisitDevices(delegate(IntPtr d){
                    if(found||!string.Equals(Id(d),endpoint,StringComparison.OrdinalIgnoreCase))return;found=true;
                    if(cancellation.IsCancellationRequested)return;
                    IntPtr client=IntPtr.Zero,render=IntPtr.Zero,format=IntPtr.Zero;bool started=false;
                    try{
                        client=ActivateInterface(d,new Guid("1CB9AD4C-DBFA-4C32-B178-C2F568A703B2"));
                        Com.Check(Com.Method<Com.Pointer>(client,8)(client,out format));var fmt=TestFormat.Read(format);
                        Guid session=Guid.NewGuid();Com.Check(Com.Method<ClientInitialize>(client,3)(client,0,0x00080000,1000000L,0,format,ref session));
                        uint capacity;Com.Check(Com.Method<Com.Count>(client,4)(client,out capacity));if(capacity==0||capacity>fmt.Rate*10)throw new InvalidOperationException("设备缓冲区无效");
                        Guid riid=new Guid("F294ACFC-3146-4483-A7BF-ADDCA7C260E2");Com.Check(Com.Method<Service>(client,14)(client,ref riid,out render));
                        int total=(int)(fmt.Rate*1.12);int written=0;long deadline=Environment.TickCount;
                        while(!cancellation.IsCancellationRequested){
                            uint padding;Com.Check(Com.Method<Com.Count>(client,6)(client,out padding));if(padding>capacity)throw new InvalidOperationException("设备缓冲区状态无效");
                            uint frames=(uint)Math.Min((int)(capacity-padding),total-written);
                            if(frames>0){var bytes=fmt.Samples(written,(int)frames,silent);IntPtr buf;Com.Check(Com.Method<RenderBuffer>(render,3)(render,frames,out buf));bool copied=false;try{Marshal.Copy(bytes,0,buf,bytes.Length);copied=true;}finally{Com.Check(Com.Method<ReleaseBuffer>(render,4)(render,frames,copied?0u:2u));}written+=(int)frames;}
                            if(!started){Com.Check(Com.Method<NoArgs>(client,10)(client));started=true;}
                            if(written>=total&&padding==0&&frames==0)break;
                            if(unchecked((uint)(Environment.TickCount-(int)deadline))>5000)throw new TimeoutException("试听设备没有及时处理音频");
                            if(cancellation.WaitHandle.WaitOne(10))break;
                        }
                    }finally{if(started&&client!=IntPtr.Zero)Com.Method<NoArgs>(client,11)(client);if(format!=IntPtr.Zero)Marshal.FreeCoTaskMem(format);Com.Release(render);Com.Release(client);}
                });
                if(!found)throw new InvalidOperationException("播放设备已离线");
            }finally{if(uninit)CoUninitialize();}
        }
        public static string FormatLabel(string packed){
            try{if(string.IsNullOrEmpty(packed))return "默认格式不可读";var b=Convert.FromBase64String(packed);if(b.Length<16)return "默认格式不可读";
                int rate=BitConverter.ToInt32(b,4),channels=BitConverter.ToUInt16(b,2),bits=BitConverter.ToUInt16(b,14),tag=BitConverter.ToUInt16(b,0);
                if(rate<=0||channels<=0||bits<=0)return "默认格式不可读";
                if(tag==0xfffe&&b.Length>=20){int valid=BitConverter.ToUInt16(b,18);if(valid>0&&valid<=bits)bits=valid;}
                return (rate/1000.0).ToString("0.###")+" kHz / "+bits+" bit / "+channels+" 声道";
            }catch{return "默认格式不可读";}
        }
        public static string DefaultIdForRole(int role){IntPtr e=Enumerator(),d=IntPtr.Zero;try{Com.Check(Com.Method<DefaultEndpoint>(e,4)(e,0,role,out d));return Id(d);}catch(COMException){return "";}finally{Com.Release(d);Com.Release(e);}}
        [StructLayout(LayoutKind.Sequential)] public struct NotificationKey{public Guid fmt;public uint pid;}
        [ComVisible(true),Guid("7991EEC9-7E89-4D85-8390-6C703CEC60C0"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        public interface IDeviceNotice {
            [PreserveSig]int OnDeviceStateChanged([MarshalAs(UnmanagedType.LPWStr)]string id,uint state);
            [PreserveSig]int OnDeviceAdded([MarshalAs(UnmanagedType.LPWStr)]string id);
            [PreserveSig]int OnDeviceRemoved([MarshalAs(UnmanagedType.LPWStr)]string id);
            [PreserveSig]int OnDefaultDeviceChanged(int flow,int role,[MarshalAs(UnmanagedType.LPWStr)]string id);
            [PreserveSig]int OnPropertyValueChanged([MarshalAs(UnmanagedType.LPWStr)]string id,NotificationKey key);
        }
        [ComVisible(true),ClassInterface(ClassInterfaceType.None)]
        public sealed class DeviceNotice:IDeviceNotice{
            readonly Action changed; public DeviceNotice(Action action){changed=action;}
            int Notify(){try{changed();}catch{}return 0;}
            public int OnDeviceStateChanged(string id,uint state){return Notify();}
            public int OnDeviceAdded(string id){return Notify();}
            public int OnDeviceRemoved(string id){return Notify();}
            public int OnDefaultDeviceChanged(int flow,int role,string id){return flow==0?Notify():0;}
            public int OnPropertyValueChanged(string id,NotificationKey key){return Notify();}
        }
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int RegisterNotice(IntPtr self,IntPtr listener);
        public sealed class DeviceWatcher:IDisposable{
            IntPtr enumerator,callback;DeviceNotice sink;
            public DeviceWatcher(Action changed){
                try{enumerator=Enumerator();sink=new DeviceNotice(changed);callback=Marshal.GetComInterfaceForObject(sink,typeof(IDeviceNotice));Com.Check(Com.Method<RegisterNotice>(enumerator,6)(enumerator,callback));}
                catch{Close(false);throw;}
            }
            void Close(bool unregister){try{if(unregister&&enumerator!=IntPtr.Zero&&callback!=IntPtr.Zero)Com.Method<RegisterNotice>(enumerator,7)(enumerator,callback);}finally{Com.Release(callback);Com.Release(enumerator);callback=enumerator=IntPtr.Zero;GC.KeepAlive(sink);sink=null;}}
            public void Dispose(){Close(true);}
        }
    }
}
