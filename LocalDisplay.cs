using F=System.Windows.Forms;
using System.Runtime.InteropServices;
using System.Text;
namespace QingTime;

// Read only RAWINPUTHEADER. Never copy key codes, mouse coordinates or input content.
internal sealed class PhysicalWake:F.NativeWindow,IDisposable
{
    [StructLayout(LayoutKind.Sequential)]struct Device {public ushort Page,Usage;public uint Flags;public IntPtr Target;}
    [StructLayout(LayoutKind.Sequential)]struct Header {public uint Type,Size;public IntPtr Device,Param;}
    [DllImport("user32.dll")]static extern bool RegisterRawInputDevices(Device[] devices,uint count,uint size);
    [DllImport("user32.dll")]static extern uint GetRawInputData(IntPtr input,uint command,out Header header,ref uint size,uint headerSize);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern uint GetRawInputDeviceInfo(IntPtr d,uint cmd,StringBuilder? value,ref uint size);
    [DllImport("cfgmgr32.dll",CharSet=CharSet.Unicode)]static extern uint CM_Locate_DevNodeW(out uint dev,string id,uint flags);
    [DllImport("cfgmgr32.dll")]static extern uint CM_Get_Parent(out uint parent,uint node,uint flags);
    [DllImport("cfgmgr32.dll",CharSet=CharSet.Unicode)]static extern uint CM_Get_Device_IDW(uint dev,StringBuilder id,uint len,uint flags);
    readonly Action wake;
    readonly Dictionary<IntPtr,bool> trust=new();
    internal PhysicalWake(Action callback){
        wake=callback;
        CreateHandle(new F.CreateParams{Parent=new IntPtr(-3),Caption="Local screen wake"});
        if(!Bind(0x2100,Handle)){DestroyHandle();throw new InvalidOperationException();}
    }
    static bool Bind(uint flags,IntPtr handle)=>RegisterRawInputDevices(new Device[]{
        new(){Page=1,Usage=2,Flags=flags,Target=handle},new(){Page=1,Usage=6,Flags=flags,Target=handle}
    },2,(uint)Marshal.SizeOf<Device>());
    internal static bool PhysicalBus(IEnumerable<string> chain){
        bool hid=false;
        foreach(var id in chain){
            if(id.StartsWith("ROOT\\")||id.Contains("VIRTUAL")||id.Contains("RDP_")||id.StartsWith("SWD\\"))return false;
            if(id.StartsWith("USB\\VID_")||id.StartsWith("BTH")||id.StartsWith("ACPI\\"))hid=true;
            if(hid&&(id.StartsWith("PCI\\")||id.StartsWith("ACPI\\PNP")))return true;
        }
        return false;
    }
    static bool Trusted(IntPtr device){
        uint size=0;
        GetRawInputDeviceInfo(device,0x20000007,null,ref size);
        if(size==0||size>2048)return false;
        var value=new StringBuilder((int)size);
        if(GetRawInputDeviceInfo(device,0x20000007,value,ref size)==uint.MaxValue)return false;
        string raw=value.ToString().ToUpperInvariant();
        int sep=raw.LastIndexOf("#{",StringComparison.Ordinal);
        if(sep<=4)return false;
        string id=raw[4..sep].Replace('#','\\');
        if(CM_Locate_DevNodeW(out var node,id,0)!=0)return false;
        var lineage=new List<string>{id};
        for(int i=0;i<16&&CM_Get_Parent(out var parent,node,0)==0;i++){
            node=parent;
            var name=new StringBuilder(512);
            if(CM_Get_Device_IDW(node,name,512,0)!=0)break;
            lineage.Add(name.ToString().ToUpperInvariant());
        }
        return PhysicalBus(lineage);
    }
    protected override void WndProc(ref F.Message msg){
        try{
            if(msg.Msg==0xfe)trust.Clear();
            if(msg.Msg==0xff){
                uint size=(uint)Marshal.SizeOf<Header>();
                if(GetRawInputData(msg.LParam,0x10000005,out var head,ref size,size)!=uint.MaxValue&&head.Device!=IntPtr.Zero&&head.Type<=1){
                    if(!trust.TryGetValue(head.Device,out bool ok))trust[head.Device]=ok=Trusted(head.Device);
                    if(ok)wake();
                }
            }
        }catch{}
        base.WndProc(ref msg);
    }
    public void Dispose(){
        if(Handle!=IntPtr.Zero){Bind(1,IntPtr.Zero);DestroyHandle();}
    }
}

public sealed partial class Shell
{
    PhysicalWake? wakeInput;
    PhysicalPanel? sleepingPanel;
    bool monitorBusy,wakeRequested,localProof;
    long wakeAfter;
    void InitScreen(){Closed+=(_,_)=>ReleaseScreen();}
    void ReleaseScreen(){
        wakeInput?.Dispose();wakeInput=null;
        if(sleepingPanel is {} panel){
            try{panel.Wake();}catch{}panel.Dispose();sleepingPanel=null;
        }
    }
    internal Sheet MonitorSheet(DesktopScreen[] candidates){
        var dlg=new Sheet("本地显示器","monitor",502){ShowInTaskbar=false};
        var select=new ComboBox{ItemsSource=candidates,Height=38,VerticalContentAlignment=VerticalAlignment.Center};
        int ix=Array.FindIndex(candidates,x=>x.Token==db.MonitorToken);
        select.SelectedIndex=ix>=0?ix:candidates.Length==1?0:-1;
        Field("实体屏幕  ·  排除虚拟屏和镜像输出",select).Into(dlg.Form);
        var help=Wrap(candidates.Length==0?"未找到可单独控制的外接屏。请检查连接方式，镜像输出或内置屏不会被关闭。":
            "先在显示器菜单开启 DDC/CI。请到屏幕前测试，熄屏后移动本地鼠标或按键。5 秒后会尝试自动亮屏，若无响应请按显示器电源键。",13);
        Box(help,"#EDF5FF",12,14).M(0,14).Into(dlg.Form);
        var status=Wrap("请确认两款远控软件仍能显示画面，再在此电脑启用。远控输入不应点亮本地屏幕。",12).M(0,12).Into(dlg.Form);
        var row=Cols(-1,0,-1);
        Btn("取消",dlg.Close,"muted","",70).Into(row);
        var button=Btn("测试唤醒",()=>{},"main","play",139).Into(row,2);
        button.IsEnabled=candidates.Length>0;
        bool running=false;
        button.Click+=async (_,_)=>{
            if(simulated||running||monitorBusy||select.SelectedItem is not DesktopScreen target)return;
            running=true;select.IsEnabled=button.IsEnabled=false;
            try{
                status.Text="请现在移动本机鼠标或按任意键唤醒屏幕。";
                localProof=false;
                bool ok=await StandbyPanel(target,true);
                if(!ok||!localProof){
                    status.Text=ok?"已尝试自动亮屏，未验证本地键鼠唤醒。请再次测试，熄屏时移动本地鼠标。":"未能验证屏幕待机与恢复，请检查 DDC/CI 和连接。";
                    status.Foreground=B(Red);return;
                }
                if(MessageBox.Show(dlg,"本地屏幕确实熄灭并被键鼠唤醒，远程画面也正常吗？","确认测试结果",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)==MessageBoxResult.Yes){
                    db.MonitorToken=target.Token;
                    if(Save()){dlg.Close();Toast("已验证。下次点「关闭本地屏幕」即可熄屏。");}
                    else db.MonitorToken="";
                }
                else{db.MonitorToken="";Save();status.Text="已停用熄屏，未更改显示布局。";}
            }finally{running=false;select.IsEnabled=button.IsEnabled=true;}
        };
        dlg.Closing+=(_,e)=>{if(running&&monitorBusy)e.Cancel=true;};
        row.M(0,18).Into(dlg.Form);
        return dlg;
    }
    void ScreenDialog(){
        if(simulated||monitorBusy)return;
        if(sleepingPanel!=null){TurnOn();return;}
        try{
            var dialog=MonitorSheet(DesktopScreens.Eligible());dialog.Owner=this;dialog.ShowDialog();
        }catch{Toast("无法读取外接屏信息，未更改任何屏幕。");}
    }
    async void TurnOff(){
        if(simulated||monitorBusy||sleepingPanel!=null)return;
        try{
            var screen=DesktopScreens.Eligible().FirstOrDefault(x=>x.Token==db.MonitorToken);
            if(screen==null){ScreenDialog();return;}
            if(!await StandbyPanel(screen,false))Toast("关闭未成功，请在托盘的「本地显示器」重新验证。");
        }catch{Toast("实体屏幕不可用，请重新测试。");}
    }
    void OnLocalInput(){
        if(sleepingPanel==null||Environment.TickCount64<wakeAfter)return;
        localProof=true;
        if(monitorBusy){wakeRequested=true;return;}
        Dispatcher.InvokeAsync(TurnOn);
    }
    async Task<bool> StandbyPanel(DesktopScreen screen,bool test){
        monitorBusy=true;wakeRequested=false;
        try{
            var panel=new PhysicalPanel(screen);
            sleepingPanel=panel;
            wakeInput=new PhysicalWake(OnLocalInput);
            if(!panel.Standby()){ReleaseScreen();return false;}
            // Ignore the click that initiated standby and the last few mouse packets.
            wakeAfter=Environment.TickCount64+500;
            if(test){
                for(int i=0;i<50&&!wakeRequested;i++)await Task.Delay(100);
                return await RestorePanel();
            }
            return true;
        }catch{ReleaseScreen();return false;}
        finally{
            monitorBusy=false;
            if(wakeRequested&&sleepingPanel!=null)_=Dispatcher.InvokeAsync(TurnOn);
        }
    }
    async Task<bool> RestorePanel(){
        if(sleepingPanel is not {} panel)return false;
        try{
            for(int i=0;i<4;i++){
                if(sleepingPanel!=panel)return false;
                panel.Wake();await Task.Delay(420);
                if(sleepingPanel==panel&&panel.IsOn()){
                    panel.Dispose();sleepingPanel=null;wakeInput?.Dispose();wakeInput=null;return true;
                }
            }
        }catch{}
        return false;
    }
    async void TurnOn(){
        if(simulated)return;
        if(monitorBusy){wakeRequested=true;return;}
        if(sleepingPanel==null){Toast("没有处于待机的本地屏幕。");return;}
        monitorBusy=true;
        try{
            if(!await RestorePanel())Toast("屏幕未确认唤醒，请重试或按实体电源键。");
        }finally{monitorBusy=false;}
    }
}
