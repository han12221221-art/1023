using System.Threading;
using Forms=System.Windows.Forms;
using System.ComponentModel;

namespace QingTime;
internal static class Program
{
    internal static EventWaitHandle? Wake,Stop;
    [STAThread]
    static int Main(string[] args)
    {
        CultureInfo.CurrentCulture=CultureInfo.GetCultureInfo("zh-CN");
        try {
            Forms.Application.SetHighDpiMode(Forms.HighDpiMode.PerMonitorV2); var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
            app.Resources.MergedDictionaries.Add(new ResourceDictionary{Source=new Uri("/QingTime;component/Theme.xaml",UriKind.Relative)});
            if(args.Contains("--icon")) { Brand.MakeIcon(args[1]); return 0; }
            System.Windows.Forms.Integration.WindowsFormsHost.EnableWindowsFormsInterop();
            if(args.Contains("--check")) return Verify.Run(args[1]);
            using var mutex=new Mutex(true,@"Local\QingTime.Single",out bool mine);
            using var wake=Wake=new EventWaitHandle(false,EventResetMode.AutoReset,@"Local\QingTime.Wake");
            using var stop=Stop=new EventWaitHandle(false,EventResetMode.AutoReset,@"Local\QingTime.Stop");
            if(args.Contains("--quit")) {
                if(!mine) {stop.Set();try { if(!mutex.WaitOne(8000)) return 2; } catch(AbandonedMutexException){} }
                return 0;
            }
            if(!mine){wake.Set();return 0;}
            var config=Disk.Load();
            var shell=new Shell(config);
            app.MainWindow=shell;
            if(!args.Contains("--tray"))shell.Show();
            app.Run();
            return 0;
        }catch(Exception ex){
            if(args.Contains("--check")){File.WriteAllText(Path.Combine(args[1],"error.txt"),ex.ToString());return 1;}
            MessageBox.Show("启动失败。未完成的操作不会自动重试。\n"+ex.GetBaseException().Message,"私人定制",MessageBoxButton.OK,MessageBoxImage.Error);
            return 1;
        }
    }
}

public sealed partial class Shell : Window
{
    readonly Config db;
    readonly Engine engine;
    readonly Pomodoro pom=new();
    readonly bool simulated;
    readonly DispatcherTimer timer=new(){ Interval=TimeSpan.FromMilliseconds(400) };
    readonly Grid frame=Cols(174,0), body=Rows(70,0);
    readonly StackPanel side=V();
    readonly Grid host=new();
    readonly TextBlock heading=T("",22,Ink,true), stamp=T("",13,Muted);
    readonly List<Action<DateTime>> live=new();
    readonly Dictionary<Guid,Alarm> warnings=new();
    readonly Border toast=Box(null,"#193761",11);
    readonly DispatcherTimer hideToast=new(){ Interval=TimeSpan.FromSeconds(3.3)};
    const int ToolsPage=7;
    readonly string[] labels={"定时关机","日程提醒","番茄专注","运行记录","软件设置","邮箱设置","备忘录","小工具"};
    readonly string[] icons={"power","date","focus","log","settings","mail","memo","tools"};
    Forms.NotifyIcon? tray;
    int page;
    Guid selected;
    bool quitting, ticking, storageError;
    string? lastStamp;
    public Shell(Config data,bool testing=false)
    {
        db=data; simulated=testing;
        engine=new Engine(db,Save){Notify=OnNotice};
        Title="私人定制";WindowStartupLocation=WindowStartupLocation.CenterScreen;
        WindowStyle=WindowStyle.None; ResizeMode=ResizeMode.NoResize;
        AllowsTransparency=true;Background=Brushes.Transparent;
        FontFamily=Ya;FontSize=14;Foreground=B(Ink);
        UseLayoutRounding=true;
        TextOptions.SetTextFormattingMode(this,TextFormattingMode.Display);
        frame.Width=922;
        var outer=Box(frame,"#F6F9FF",20,0,"#D2E2F6");
        outer.Effect=Shadow(19,5,.18,"#133765");
        var view=new Viewbox{Stretch=Stretch.Uniform,Child=outer,Margin=new(14)};
        Content=view;
        var rail=new Grid();
        var railBg=Box(rail);railBg.Background=Grad("#E3F1FF","#EFF6FF",82);railBg.CornerRadius=new(19,0,0,19);
        railBg.Into(frame);
        Box(null,"#D8E8FA",0).Sized(1).Align(HorizontalAlignment.Right,VerticalAlignment.Stretch).Into(rail);
        var logo=H(new Brand(39){Effect=Shadow(10,3,.22,Blue)},T("私人定制",19,Ink,true).M(10));
        logo.M(20,24).Align(HorizontalAlignment.Left,VerticalAlignment.Top).Into(rail);
        side.M(13,88,13,0).Into(rail);
        var low=V().M(13,0,13,19).Align(HorizontalAlignment.Stretch,VerticalAlignment.Bottom).Into(rail);
        lower=low;
        body.M(26,0,26,20).Into(frame,1);
        var bar=Cols(-1,0,-1);
        bar.Background=Brushes.Transparent;
        bar.MouseLeftButtonDown+=(_,e)=>{if(e.ButtonState==MouseButtonState.Pressed)DragMove();};
        rail.MouseLeftButtonDown+=(_,e)=>{if(e.ButtonState==MouseButtonState.Pressed)DragMove();};
        heading.Into(bar);
        H(Ico("date",15,Muted).M(0,1,7),stamp).Align(HorizontalAlignment.Right).M(0,0,16).Into(bar,1);
        H(Mini("min","最小化",()=>WindowState=WindowState.Minimized,Muted,16),
           Mini("x","关闭窗口",Close,Muted,16)).M(0,0,-9).Into(bar,2);
        bar.Into(body);host.Into(body,0,1);
        toast.Visibility=Visibility.Collapsed;toast.IsHitTestVisible=false;toast.Padding=new(18,11,18,11);
        toast.Align(HorizontalAlignment.Center,VerticalAlignment.Bottom).M(0,0,0,8).Into(body,0,1);
        toast.Effect=Shadow();hideToast.Tick+=(_,_)=>{toast.Visibility=Visibility.Collapsed;hideToast.Stop();};
        if(!simulated) { MakeTray(); BindCapture(); }
        Closing+=ClosingWindow;
        Navigate(ToolsPage);
        if(!simulated) {timer.Tick+=(_,_)=>Tick();timer.Start();}
    }
    readonly StackPanel lower;
    void MakeTray()
    {
        var menu=new Forms.ContextMenuStrip{ShowImageMargin=false};
        void Entry(string title,Action run) => menu.Items.Add(title,null,(_,_)=>Dispatcher.InvokeAsync(run));
        Entry("打开私人定制",Restore);
        Entry("截图",()=>BeginClip());
        Entry("计算器",LaunchCalc);
        Entry("新建关机计划",()=>{Restore();Navigate(0);EditPlan(null);});
        Entry("添加日程提醒",()=>{Restore();Navigate(1);EditPlan(null,true);});
        Entry("番茄专注",()=>{Restore();Navigate(2);});
        menu.Items.Add(new Forms.ToolStripSeparator());
        Entry("暂停 / 恢复最近计划",()=>{if(Nearest(true) is {} p)engine.Pause(p,DateTime.Now);else Bubble("还没有已启用的计划");});
        Entry("仅取消最近一次",()=>{if(Nearest() is {} p)engine.Change(p,Response.Skip,DateTime.Now,p.Serial);else Bubble("没有待执行的任务");});
        Entry("停用所有电源计划",()=>{Restore();DisableAll();});
        menu.Items.Add(new Forms.ToolStripSeparator()); Entry("退出私人定制",Quit);
        tray=new Forms.NotifyIcon{Icon=System.Drawing.Icon.ExtractAssociatedIcon(Environment.ProcessPath!)??System.Drawing.SystemIcons.Application,
            Text="私人定制",Visible=true,ContextMenuStrip=menu};
        tray.MouseClick+=(_,e)=>{if(e.Button==Forms.MouseButtons.Left)Dispatcher.InvokeAsync(Restore);};
        tray.BalloonTipClicked+=(_,_)=>Dispatcher.InvokeAsync(Restore);
    }
    Plan? Nearest(bool allowPaused=false) => db.Plans.Where(p=>!p.Reminder&&p.Enabled&&(!p.Paused||allowPaused)).OrderBy(p=>p.Due).FirstOrDefault();
    void Restore()
    {
        if(!IsVisible)Show();WindowState=WindowState.Normal;Activate();
        foreach(var w in OwnedWindows.OfType<Window>()) if(w.IsVisible)w.Activate();
    }
    void ClosingWindow(object? sender,CancelEventArgs e)
    {
        if(quitting||simulated)return;
        e.Cancel=true;
        if(db.TrayClose) {Hide();Bubble("已在托盘运行，点击托盘图标可打开。");}
        else Dispatcher.InvokeAsync(Quit);
    }
    void Quit()
    {
        if(quitting)return;
        quitting=true;timer.Stop();hideToast.Stop();
        CloseTools();
        if(tray!=null){tray.Visible=false;tray.Dispose();tray=null;}
        foreach(var a in warnings.Values.ToList())a.End();
        Application.Current.Shutdown();
    }
    bool Save()
    {
        if(simulated)return true;
        try { Disk.Save(db); storageError=false; return true; }
        catch(Exception ex) {
            if(!storageError) {Bubble("保存失败，电源任务将暂停执行。"); Toast("保存失败 · "+ex.Message);}
            storageError=true; return false;
        }
    }
    void Bubble(string text) { if(tray!=null)tray.ShowBalloonTip(4000,"私人定制",text,Forms.ToolTipIcon.Info); }
    void Toast(string text)
    {
        if(!IsVisible&&!simulated){Bubble(text);return;}
        var child=Wrap(text,13,White);child.MaxWidth=540;toast.Child=child;toast.Visibility=Visibility.Visible;
        hideToast.Stop();hideToast.Start();
    }
    void Chime(){if(db.Chime&&!simulated)System.Media.SystemSounds.Asterisk.Play();}
    void Tick()
    {
        if(quitting||ticking)return;
        ticking=true;
        try {
            if(Program.Stop?.WaitOne(0)==true){Quit();return;}
            if(Program.Wake?.WaitOne(0)==true) Restore();
            var now=DateTime.Now;
            if(db.StatsDay!=now.Date) {db.StatsDay=now.Date;db.Sessions=db.Minutes=0;Save();if(page is 2 or 6)Navigate(page);}
            engine.Tick(now,SystemPower.LastInput(now));
            CheckMemos(now);
            if(pom.Tick(now,db)) FocusFinished();
            PaintTime(now);
            foreach(var w in warnings.Values.ToArray())w.Refresh(now);
        } finally {ticking=false;}
    }
    void PaintTime(DateTime now)
    {
        var next=now.ToString("M月d日  ddd    ")+Fmt.Clock(now,true);
        if(lastStamp!=next){stamp.Text=next;lastStamp=next;}
        if(tray!=null){
            var text=Nearest() is {} p ? $"私人定制 · 距{p.Job} {Fmt.Left(p,now)}": "私人定制";
            if(pom.Running)text+=" · "+(pom.Rest?"休息 ":"专注 ")+Fmt.Span(pom.Left(now));
            if(tray.Text!=text)tray.Text=text;
        }
        if(IsVisible||simulated)foreach(var update in live.ToArray()) update(now);
    }
    void EndAlert(Plan p){if(warnings.Remove(p.Id,out var a))a.End();}
    void OnNotice(Notice notice,Plan p,string info)
    {
        switch(notice){
            case Notice.Show:
                EndAlert(p);
                int serial=p.Serial;
                var original=p.Due;
                var alert=new Alarm(p,false,response=>{
                    if(engine.Current(p,serial))engine.Change(p,response,DateTime.Now,serial);
                    else if(response!=Response.Hide&&p.AutoDelays>0&&engine.Current(p,serial+1))
                        engine.Change(p,response,DateTime.Now,serial+1,original);
                },db.Guard);
                warnings[p.Id]=alert;
                alert.Show(); Chime(); break;
            case Notice.Deferred:
                if(warnings.Remove(p.Id,out var prior))prior.Automatic(p.Due);
                Toast(info);break;
            case Notice.Close:
                EndAlert(p);if(info.Length!=0)Toast(info);break;
            case Notice.LastMinute:
                if(p.Lead>60){Chime();Bubble($"即将{p.Job}，剩余不到 1 分钟");}break;
            case Notice.Reminder: ReminderAlert(p,info);break;
            case Notice.Skip:
                EndAlert(p);Toast(p.Name+" · "+info);break;
            case Notice.Power:
                EndAlert(p);if(!simulated)_=Execute(p,info);break;
            case Notice.Failure:
                EndAlert(p);Toast(info);break;
        }
        if(notice is not Notice.LastMinute && page is 0 or 1 or 3) Navigate(page);
    }
    async Task Execute(Plan p,string time)
    {
        try {
            await SystemPower.Submit(p.Job); db.Record(p.Name,"系统已接受"+p.Job+"请求");Save();
            if(p.Job==Job.关机){
                await Task.Delay(TimeSpan.FromSeconds(90));
                if(!quitting) await ReportFailure(p,"系统已接收请求，但 90 秒后仍在运行",time);
            }
        }
        catch(Exception ex){await ReportFailure(p,ex.Message,time);}
        if(page==3) Navigate(3);
    }
    async Task ReportFailure(Plan p,string reason,string time)
    {
        var msg=$"{p.Job}失败 · {reason}"; db.Record(p.Name,msg); Save(); Toast(msg);
        if(simulated||!db.ReserveFailure(p.Job,DateTime.Now))return;
        if(!Save())return;
        try { await db.Mail.Send(p.Job+"请求失败",$"计划　{p.Name}\r\n动作　{p.Job}\r\n时间　{time}\r\n电脑　{Environment.MachineName}\r\n原因　{reason}");
            db.Record("邮件通知","已发送失败通知"); }
        catch(Exception ex){var text="通知未发出 · "+MailOptions.Reason(ex);db.Record("邮件通知",text);Toast(text);}
        Save();
    }
}
