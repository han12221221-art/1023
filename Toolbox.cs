using System.Diagnostics;
using System.Runtime.InteropServices;
using Forms=System.Windows.Forms;
using SD=System.Drawing;

namespace QingTime;

internal enum EntryMode { Select, Long, Read, Translate }
internal sealed class ClipHotkey:Forms.NativeWindow,IDisposable
{
    const int Id=0x5143;
    const uint NoRepeat=0x4000;
    [DllImport("user32.dll",SetLastError=true)]
    static extern bool RegisterHotKey(IntPtr h,int id,uint modifiers,uint key);
    [DllImport("user32.dll")]
    static extern bool UnregisterHotKey(IntPtr h,int id);
    internal static readonly string[] Names={"Ctrl + Alt + A","Ctrl + Alt + S","Ctrl + Shift + A","关闭"};
    internal bool Registered {get;private set;}
    readonly Action pressed;
    internal ClipHotkey(Action trigger)
    {
        pressed=trigger;
        CreateHandle(new Forms.CreateParams{Caption="QingTime.Capture",Parent=new IntPtr(-3)});
    }
    public bool Bind(int which)
    {
        if(Registered){UnregisterHotKey(Handle,Id);Registered=false;}
        if(which==3)return true;
        Registered=RegisterHotKey(Handle,Id,NoRepeat|(which==2?6u:3u),which==1?0x53u:0x41u);
        return Registered;
    }
    protected override void WndProc(ref Forms.Message m)
    {
        if(m.Msg==0x0312 && (int)m.WParam==Id){pressed();return;}
        base.WndProc(ref m);
    }
    public void Dispose(){if(Handle!=IntPtr.Zero){Bind(3);DestroyHandle();}}
}

public sealed partial class Shell
{
    ClipHotkey? hotkey;
    RegionEditor? capture;
    bool waitingClip;
    readonly List<PinnedImage> pins=new();
    bool Conflict=>!simulated&&db.CaptureShortcut!=3&&hotkey?.Registered!=true;
    string KeyName=>ClipHotkey.Names[Math.Clamp(db.CaptureShortcut,0,3)];
    void BindCapture()
    {
        db.CaptureShortcut=Math.Clamp(db.CaptureShortcut,0,3);
        try{
            hotkey=new ClipHotkey(()=>Dispatcher.InvokeAsync(()=>BeginClip()));
            if(!hotkey.Bind(db.CaptureShortcut))Bubble(KeyName+" 可能已被微信等程序占用，请在软件设置中重试或换键。");
        }catch{Bubble("快捷键不可用，仍可从小工具或托盘截图。");}
    }
    void CloseTools()
    {
        hotkey?.Dispose();
        capture?.Close();
        foreach(var pin in pins.ToArray())pin.Close();
    }
    void LaunchCalc()
    {
        if(simulated)return;
        try{using var p=Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory,"calc.exe")){UseShellExecute=true});}
        catch{Toast("未能打开计算器，请检查 Windows 计算器是否可用。");}
    }
    async void SystemClip()
    {
        if(simulated||waitingClip||capture!=null)return;
        bool restore=IsVisible;
        waitingClip=true;
        try{
            if(restore)Hide();
            await Task.Delay(220);
            if(quitting)return;
            using var p=Process.Start(new ProcessStartInfo("ms-screenclip:"){UseShellExecute=true});
            if(restore)Bubble("系统截图结束后，可从托盘打开私人定制。");
        }catch{if(restore&&!quitting)Restore();Toast("请检查 Windows 截图工具是否可用。");}
        finally{waitingClip=false;}
    }
    [StructLayout(LayoutKind.Explicit,Size=40)] // INPUT on Windows x64
    struct KeyInput {
        [FieldOffset(0)] public uint Type;
        [FieldOffset(8)] public ushort KeyCode;
        [FieldOffset(12)] public uint Flags;
    }
    [DllImport("user32.dll")] static extern uint SendInput(uint count,KeyInput[] keys,int size);
    async void RecordScreen()
    {
        if(simulated||waitingClip||capture!=null)return;
        if(!OperatingSystem.IsWindowsVersionAtLeast(10,0,22621)){
            Toast("系统录屏需要 Windows 11 和新版截图工具。");return;
        }
        bool restore=IsVisible;
        waitingClip=true;
        try{
            if(restore)Hide();
            await Task.Delay(230);
            if(quitting)return;
            if(Keyboard.Modifiers!=ModifierKeys.None)throw new InvalidOperationException();
            // Invoke the same region picker as Win + Shift + R. The user still chooses Start.
            static KeyInput Key(ushort vk,bool up=false)=>new(){Type=1,KeyCode=vk,Flags=up?2u:0u};
            KeyInput[] keys={Key(0x5B),Key(0x10),Key(0x52),Key(0x52,true),Key(0x10,true),Key(0x5B,true)};
            var sent=SendInput(6,keys,40);
            if(sent!=6){
                if(sent>0)SendInput(3,keys[3..],40);
                throw new InvalidOperationException();
            }
        }catch{if(restore&&!quitting)Restore();Toast("请松开组合键，并检查 Windows 截图工具是否已更新。");}
        finally{waitingClip=false;}
    }
    void KeepPin(SD.Bitmap image,SD.Rectangle at)
    {
        var w=new PinnedImage(image,at);pins.Add(w);
        w.FormClosed+=(_,_)=>pins.Remove(w);
        w.Show();
    }
    async void BeginClip(EntryMode mode=EntryMode.Select,bool hideShell=false)
    {
        if(simulated||waitingClip||quitting)return;
        if(capture!=null){capture.BringBack();return;}
        bool hidden=hideShell&&IsVisible&&WindowState!=WindowState.Minimized;
        waitingClip=true;
        void RestoreIfNeeded(){
            if(hidden&&!quitting){ShowActivated=false;Show();ShowActivated=true;}
        }
        try{
            if(hidden)Hide();
            await Task.Delay(hidden?195:105);
            if(quitting)return;
            var virtualRect=Forms.SystemInformation.VirtualScreen;
            var snap=ShotPixels.Grab(virtualRect);
            try{
                var editor=new RegionEditor(snap,virtualRect,mode,db,KeepPin,()=>{Restore();Navigate(4);});
                capture=editor;
                editor.FormClosed+=(_,_)=>{capture=null;RestoreIfNeeded();};
                editor.Show();editor.Activate();
            }catch{capture?.Dispose();capture=null;snap.Dispose();throw;}
        }catch{RestoreIfNeeded();Toast("无法读取桌面，请退出受保护的画面后重试。");}
        finally{waitingClip=false;}
    }
    FrameworkElement ToolsHome()
    {
        var pageRoot=Rows(202,51,0,12,0,86);
        var hero=new Grid();
        var cover=Card(hero);cover.Background=Grad("#EFF6FF","#D9EBFF",20);cover.BorderBrush=B("#C9E1FF");cover.Into(pageRoot);
        new ClipArt().Into(hero);
        var shortcut=H();
        if(Conflict){
            Btn("快捷键被占用 · 去处理",()=>Navigate(4),"link","keyboard",186,34,13).Into(shortcut);
        }else if(db.CaptureShortcut!=3){
            foreach(var s in KeyName.Split(" + ")){
                if(shortcut.Children.Count>0)T("+",13,"#758DB5",true).M(5,0,5).Into(shortcut);
                var key=Box(T(s,13,"#395478",true,true).Align(),"#FAFEFF",6,0,"#CFDFF5");
                key.Padding=new(9,4,9,5);key.Into(shortcut);
            }
        }else Btn("开启快捷键",()=>Navigate(4),"link","keyboard",128,34).Into(shortcut);
        var cta=Btn("开始截图",()=>BeginClip(EntryMode.Select,true),"main","capture",139,44,16);
        V(T("屏幕截图",25,Ink,true),T("框选后标注、打码或置顶，完成后按 Ctrl + V 粘贴",13,"#49678F").M(0,9),
            H(cta,shortcut.M(17)).M(0,22),
            Btn("Windows 自带截图工具",SystemClip,"link","tray",176,28,12).Align(HorizontalAlignment.Left).M(-8,10))
            .Align(HorizontalAlignment.Left).M(26,5).Into(hero);
        var caption=Cols(0,-1);
        T("常用工具",16,Ink,true).Into(caption);
        Btn("快捷键与 AI 设置",()=>Navigate(4),"link","settings",148,34,13).M(0,0,-7).Into(caption,1);
        caption.M(1,4).Into(pageRoot,0,1);
        var first=Cols(0,12,0);first.Into(pageRoot,0,2);
        var second=Cols(0,12,0);second.Into(pageRoot,0,4);
        void Tool(Grid group,int col,string icon,string title,string desc,string fg,string bg,Action action){
            var body=Cols(-1,0,-1);
            IconBox(icon,fg,bg,48).M(0,0,15).Into(body);
            V(T(title,16,Ink,true),T(desc,12,Muted).M(0,6)).Align(HorizontalAlignment.Left).Into(body,1);
            Ico("next",17,"#8AA2C3").Into(body,2);
            var b=Btn(title,action);b.Content=body.M(19,0,15);b.Padding=new(0);
            b.Height=double.NaN;b.VerticalAlignment=VerticalAlignment.Stretch;b.HorizontalContentAlignment=HorizontalAlignment.Stretch;
            Card(b).Into(group,col);
        }
        Tool(first,0,"calc","计算器","打开 Windows 计算器","#146BF0","#E8F2FF",LaunchCalc);
        Tool(first,2,"record","屏幕录制","Windows 录屏 · Win + Shift + R","#008976","#DCF8F1",RecordScreen);
        Tool(second,0,"ocr","提取文字","原位选字 · 拖选后直接复制","#8452CD","#F1EBFF",()=>BeginClip(EntryMode.Read,true));
        Tool(second,2,"translate","截图翻译","中英离线互译 · 图片原位显示","#CB7213","#FFF1DC",()=>BeginClip(EntryMode.Translate,true));
        var monitor=Cols(-1,0,-1,-1);
        IconBox("monitor","#2467CC","#E6F1FF",38).M(0,0,12).Into(monitor);
        V(T("本地显示器",15,Ink,true),T("仅控制已验证的实体屏幕，主机保持运行",12,Muted).M(0,4)).Align(HorizontalAlignment.Left).Into(monitor,1);
        Btn("关闭本地屏幕",TurnOff,"outline","",125,37,13).Into(monitor,2);
        Btn("开启屏幕",TurnOn,"soft","",93,37,13).M(9).Into(monitor,3);
        var screenCard=Card(monitor,14);screenCard.M(0,12).Into(pageRoot,0,5);
        return pageRoot;
    }
    FrameworkElement CapturePrefs()
    {
        var group=V();
        var row=Cols(-1,0,-1);
        IconBox("keyboard",Blue,"#EDF5FF",37).M(0,0,14).Into(row);
        V(T("截图快捷键",14,Ink,true),
          T(Conflict?"快捷键被占用，请先修改微信等程序的快捷键，或换一组。":"全局生效，Windows 原有的 Win + Shift + S 仍可使用。",12,Conflict?Red:Muted).M(0,4)).Align(HorizontalAlignment.Left).Into(row,1);
        Btn(Conflict?"重试 / 换键":db.CaptureShortcut==3?"已关闭":KeyName,ChooseShortcut,"outline","",150,36,13).Into(row,2);
        row.Sized(double.NaN,69).Into(group);Rule().Into(group);
        var ai=Cols(-1,0,-1,-1);
        IconBox("spark","#734FDA","#F2ECFF",37).M(0,0,14).Into(ai);
        V(T("DeepSeek API Key",14,Ink,true),T("默认离线处理。测试连接仅查询模型列表。",12,Muted).M(0,4))
            .Align(HorizontalAlignment.Left).Into(ai,1);
        Btn("测试连接",()=>EditKey(true),"soft","play",112,36,13).M(0,0,9).Into(ai,2);
        Btn(string.IsNullOrEmpty(db.DeepSeekSecret)?"设置密钥":"管理密钥",()=>EditKey(),"outline","",106,36,13).Into(ai,3);
        ai.Sized(double.NaN,69).Into(group);
        var card=Card(group);card.Padding=new(19,4,19,4);return card;
    }
    void ChooseShortcut()
    {
        var dlg=new Sheet("截图快捷键","keyboard",500){Owner=this,ShowInTaskbar=false};
        int choice=db.CaptureShortcut;
        var options=V();
        var message=Wrap("如果其他程序正在使用同一组键，可在该程序中释放后重试，或在这里换一组。");
        for(int i=0;i<ClipHotkey.Names.Length;i++){
            int id=i;
            var radio=new RadioButton{Content=i==3?"关闭快捷键":ClipHotkey.Names[i],IsChecked=i==choice,FontSize=14,Margin=new(5,9,5,9)};
            radio.Checked+=(_,_)=>choice=id;
            radio.Into(options);
        }
        message.Into(dlg.Form);Box(options,Light,12,12).M(0,12).Into(dlg.Form);
        Btn("保存并重试",()=>{
            if(simulated)return;
            if(hotkey==null){BindCapture();}
            int last=db.CaptureShortcut;
            if(hotkey==null||!hotkey.Bind(choice)){
                hotkey?.Bind(last);
                message.Text="这组快捷键暂不可用，请释放冲突后重试或选另一组。";message.Foreground=B(Red);return;
            }
            db.CaptureShortcut=choice;
            if(!Save()){db.CaptureShortcut=last;hotkey.Bind(last);return;}
            dlg.Close();Navigate(4);Toast(choice==3?"截图快捷键已关闭":"截图快捷键已生效");
        },"main","check",146,39).Align(HorizontalAlignment.Right).M(0,16).Into(dlg.Form);
        dlg.ShowDialog();
    }
    void EditKey(bool probe=false){
        var dlg=KeyDialog(probe);dlg.Owner=this;dlg.ShowDialog();
    }
    internal Sheet KeyDialog(bool probe=false)
    {
        var dlg=new Sheet("DeepSeek API Key","spark",496){ShowInTaskbar=false};
        var secret=new PasswordBox{MaxLength=512}.Tip("DeepSeek API Key");
        var label=Wrap("本机识字和中英原位翻译无需密钥。测试仅查询模型列表。手动选择 AI 识别、精准翻译或修图时才提交内容，可能产生费用。密钥由 Windows 在本机加密保存。");
        label.Into(dlg.Form);
        Field(string.IsNullOrEmpty(db.DeepSeekSecret)?"输入 API Key":"已保存，输入新密钥可替换",secret).M(0,15).Into(dlg.Form);
        var bar=Cols(0,-1,-1);
        void UpdateKey(bool clear){
            var old=db.DeepSeekSecret;
            try{
                if(clear&&!Ask("清除密钥","要从此电脑的私人定制设置中移除密钥吗？"))return;
                db.DeepSeekSecret=clear?"":ClipAI.Protect(secret.Password);
                if(!Save()){db.DeepSeekSecret=old;return;}
                dlg.Close();Navigate(4);Toast(clear?"密钥已清除":"密钥已加密保存在本机");
            }catch{db.DeepSeekSecret=old;label.Text="请检查密钥是否完整，不要包含空格或换行。";label.Foreground=B(Red);}
        }
        if(!string.IsNullOrEmpty(db.DeepSeekSecret))Btn("清除密钥",()=>UpdateKey(true),"alert","trash",115).Into(bar);
        var test=Btn("测试连接",()=>{},"outline","play",117,38,13).Align().M(0,0,10).Into(bar,1);
        var stopTest=new System.Threading.CancellationTokenSource();
        dlg.Closed+=(_,_)=>stopTest.Cancel();
        test.Click+=async (_,_)=>{
            if(simulated||!test.IsEnabled)return;
            test.IsEnabled=false;
            try{
                var key=secret.Password.Length>0?ClipAI.Protect(secret.Password):db.DeepSeekSecret;
                if(string.IsNullOrEmpty(key)){label.Text="请先填写密钥。";label.Foreground=B(Red);return;}
                label.Foreground=B(Muted);label.Text="正在测试连接，仅验证密钥，不发送截图或文字…";
                label.Text=await ClipAI.Probe(key,stopTest.Token);
                label.Foreground=B(Teal);
            }catch(Exception ex){
                label.Foreground=B(Red);
                label.Text=ex switch{InvalidDataException=>ex.Message,OperationCanceledException=>"连接超时，请检查网络。",
                    ArgumentException=>"请检查密钥格式。",_=>"连接失败，请检查网络或重新输入密钥。"};
            }finally{test.IsEnabled=true;}
        };
        Btn("保存密钥",()=>UpdateKey(false),"main","check",124).Into(bar,2);
        bar.M(0,18).Into(dlg.Form);dlg.Closed+=(_,_)=>secret.Clear();dlg.ContentRendered+=(_,_)=>{
            if(probe&&!string.IsNullOrEmpty(db.DeepSeekSecret))test.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            else secret.Focus();
        };
        return dlg;
    }
}

internal sealed class ClipArt:FrameworkElement
{
    public ClipArt(){IsHitTestVisible=false;ClipToBounds=true;}
    protected override void OnRender(DrawingContext d)
    {
        if(ActualHeight<1)return;
        d.PushClip(new RectangleGeometry(new Rect(0,0,ActualWidth,ActualHeight),15,15));
        d.PushTransform(new TranslateTransform(ActualWidth-324,0));
        void Fill(string color,string path)=>d.DrawGeometry(B(color),null,Geometry.Parse(path));
        void Star(double x,double y,double size,string color){
            d.PushTransform(new TranslateTransform(x,y));d.PushTransform(new ScaleTransform(size,size));
            Fill(color,"M0,-1 Q.12,-.1 .94,0 Q.12,.1 0,1 Q-.12,.1 -.94,0 Q-.12,-.1 0,-1");d.Pop();d.Pop();
        }
        d.DrawEllipse(B("#69B6D8FF"),null,new(213,115),143,143);
        d.DrawEllipse(null,new Pen(B("#A5FFFFFF"),1),new(210,118),165,165);
        d.PushTransform(new RotateTransform(-7,165,106));
        d.DrawRoundedRectangle(B("#364081D0"),null,new(66,53,195,127),16,16);
        d.DrawRoundedRectangle(B("#F9FDFF"),null,new(60,43,195,127),15,15);
        for(int i=0;i<3;i++)d.DrawEllipse(B(new[]{"#FF9976","#FFCC61","#4ED1B2"}[i]),null,new(75+10*i,54),3,3);
        d.PushClip(new RectangleGeometry(new Rect(67,64,181,99),9,9));
        d.DrawRectangle(Grad("#6AAEFF","#C6EEFF"),null,new(67,64,181,99));
        d.DrawEllipse(B("#FFF0AB"),null,new(202,91),14,14);
        Fill("#C4E5FF","M60,134 L104,91 124,111 137,100 179,143 214,109 252,134 V170 H60Z");
        Fill("#749FFA","M47,163 L103,108 136,131 166,95 210,137 242,121 265,150 V175 H47Z");
        Fill("#3776E3","M44,168 Q93,125 142,136 Q193,150 256,109 V170Z");
        Fill("#255BCB","M35,144 Q120,146 148,157 Q200,133 255,155 V173 H35Z");
        d.Pop();d.Pop();
        var p=new Pen(B("#04BD96"),2.6);
        d.DrawRoundedRectangle(null,p,new(108,52,150,103),2,2);
        foreach(var (x,y) in new[]{(108,52),(258,52),(108,155),(258,155)})
            d.DrawRoundedRectangle(B(White),p,new(x-4,y-4,8,8),2,2);
        d.DrawGeometry(B(Blue),new Pen(B("#FFFFFF"),3){LineJoin=PenLineJoin.Round},Geometry.Parse("M216,123 L275,149 248,155 260,178 247,185 235,160 218,178 Z"));
        Star(48,45,10,White);Star(280,75,8,White);Star(295,106,4,"#78B0FF");Star(35,162,6,"#6FA3F9");
        d.Pop();d.Pop();
    }
}
