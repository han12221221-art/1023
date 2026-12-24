using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using F=System.Windows.Forms;

namespace QingTime;

internal sealed record DesktopScreen(string Name,string Source,string Token,int Link,IntPtr Monitor)
{
    public override string ToString()=>Name+"  ·  "+Source.Replace(@"\\.\","",StringComparison.Ordinal);
    internal bool Virtual=>Link is 16 or 17 or 18 || Name.Contains("Virtual",StringComparison.OrdinalIgnoreCase);
    internal bool External=>!Virtual&&Link is 0 or 4 or 5 or 10&&Monitor!=IntPtr.Zero&&Token!="";
}
// Read-only display topology. Never change display modes, disconnect outputs,
// disable a device or send SC_MONITORPOWER to the desktop.
internal static class DesktopScreens
{
    [StructLayout(LayoutKind.Sequential,Pack=4,CharSet=CharSet.Unicode)]
    struct Source {
        public uint Type,Size;public long Adapter;public uint Id;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst=32)]public string Gdi;
    }
    [StructLayout(LayoutKind.Sequential,Pack=4,CharSet=CharSet.Unicode)]
    struct Target {
        public uint Type,Size;public long Adapter;public uint Id;
        public uint Flags;public int Technology;public ushort Make,Model;public uint Connection;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst=64)]public string Friendly;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst=128)]public string Device;
    }
    [StructLayout(LayoutKind.Explicit,Size=72)]
    struct PathInfo {
        [FieldOffset(0)]public long From;
        [FieldOffset(8)]public uint SourceId;
        [FieldOffset(20)]public long To;
        [FieldOffset(28)]public uint TargetId;
        [FieldOffset(36)]public int Link;
    }
    [StructLayout(LayoutKind.Explicit,Size=64)]struct ModeInfo{[FieldOffset(0)]public int Type;}
    [DllImport("user32.dll")]static extern int GetDisplayConfigBufferSizes(uint flags,out uint paths,out uint modes);
    [DllImport("user32.dll")]static extern int QueryDisplayConfig(uint flags,ref uint paths,[Out] PathInfo[] path,ref uint modes,[Out] ModeInfo[] mode,IntPtr topology);
    [DllImport("user32.dll")]static extern int DisplayConfigGetDeviceInfo(ref Source info);
    [DllImport("user32.dll")]static extern int DisplayConfigGetDeviceInfo(ref Target info);
    [DllImport("user32.dll")]static extern IntPtr MonitorFromPoint(System.Drawing.Point point,uint flags);
    internal static List<DesktopScreen> Active(){
        var list=new List<DesktopScreen>();
        if(GetDisplayConfigBufferSizes(2,out uint n,out uint k)!=0||n==0||n>256||k>1024)return list;
        var paths=new PathInfo[n];var modes=new ModeInfo[k];
        if(QueryDisplayConfig(2,ref n,paths,ref k,modes,IntPtr.Zero)!=0)return list;
        foreach(var path in paths.Take((int)n)){
            var src=new Source{Size=(uint)Marshal.SizeOf<Source>(),Type=1,Adapter=path.From,Id=path.SourceId};
            var dst=new Target{Size=(uint)Marshal.SizeOf<Target>(),Type=2,Adapter=path.To,Id=path.TargetId};
            if(DisplayConfigGetDeviceInfo(ref src)!=0||DisplayConfigGetDeviceInfo(ref dst)!=0)continue;
            var screen=F.Screen.AllScreens.FirstOrDefault(s=>s.DeviceName==src.Gdi);
            var handle=screen==null?IntPtr.Zero:MonitorFromPoint(screen.Bounds.Location,0);
            var token=string.IsNullOrEmpty(dst.Device)?"":Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(dst.Device)));
            list.Add(new(string.IsNullOrEmpty(dst.Friendly)?"显示器":dst.Friendly,src.Gdi,token,path.Link,handle));
        }
        return list;
    }
    internal static DesktopScreen[] Eligible(){
        var all=Active();
        return all.Where(x=>x.External&&all.Count(y=>x.Source==y.Source||x.Token==y.Token)==1).ToArray();
    }
}

internal sealed class PhysicalPanel : IDisposable
{
    [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]
    struct Physical{
        public IntPtr Handle;
        [MarshalAs(UnmanagedType.ByValTStr,SizeConst=128)]public string Description;
    }
    [DllImport("dxva2.dll")]static extern bool GetNumberOfPhysicalMonitorsFromHMONITOR(IntPtr h,out uint count);
    [DllImport("dxva2.dll")]static extern bool GetPhysicalMonitorsFromHMONITOR(IntPtr h,uint count,[Out]Physical[] result);
    [DllImport("dxva2.dll")]static extern bool DestroyPhysicalMonitor(IntPtr h);
    [DllImport("dxva2.dll")]static extern bool GetVCPFeatureAndVCPFeatureReply(IntPtr h,byte code,IntPtr type,out uint current,out uint max);
    [DllImport("dxva2.dll")]static extern bool SetVCPFeature(IntPtr h,byte code,uint value);
    IntPtr handle;
    const byte PowerMode=0xD6;
    internal PhysicalPanel(DesktopScreen choice){
        var active=DesktopScreens.Eligible().SingleOrDefault(s=>s.Token==choice.Token);
        if(active==null||!GetNumberOfPhysicalMonitorsFromHMONITOR(active.Monitor,out var n)||n!=1)throw new InvalidOperationException();
        Physical[] panel=new Physical[1];
        if(!GetPhysicalMonitorsFromHMONITOR(active.Monitor,n,panel)||panel[0].Handle==IntPtr.Zero)throw new InvalidOperationException();
        handle=panel[0].Handle;
    }
    internal bool IsOn()=>handle!=IntPtr.Zero&&GetVCPFeatureAndVCPFeatureReply(handle,PowerMode,IntPtr.Zero,out uint mode,out _)&&mode==1;
    internal bool Standby()=>IsOn()&&SetVCPFeature(handle,PowerMode,2);
    internal bool Wake()=>handle!=IntPtr.Zero&&SetVCPFeature(handle,PowerMode,1);
    public void Dispose(){if(handle!=IntPtr.Zero)DestroyPhysicalMonitor(handle);handle=IntPtr.Zero;}
}
