using System.Windows.Media.Imaging;
namespace QingTime;
internal static partial class Verify
{
    internal static int Run(string dir)
    {
        Directory.CreateDirectory(dir);
        using var output=new StreamWriter(Path.Combine(dir,"checks.txt"));
        int passed=0;
        void Assert(bool ok,string name) {
            if(!ok)throw new Exception(name);
            output.WriteLine($"PASS  {++passed}  {name}");output.Flush();
        }
        Tests(Assert);PersonalTests(Assert);NewChecks(Assert);
        var sample=new Config();
        var win=new Shell(sample,true);
        void Draw(Window w,string name)
        {
            var element=(FrameworkElement)w.Content;
            var size=new Size(1250,980);
            if(double.IsFinite(w.Width))size=new(w.Width,w.Height);
            element.Measure(size);
            if(double.IsNaN(w.Width))size=element.DesiredSize;
            element.Arrange(new Rect(size));element.UpdateLayout();
            var bmp=new RenderTargetBitmap((int)Math.Ceiling(size.Width),(int)Math.Ceiling(size.Height),96,96,PixelFormats.Pbgra32);
            bmp.Render(element);var enc=new PngBitmapEncoder();enc.Frames.Add(BitmapFrame.Create(bmp));
            using var stream=File.Create(Path.Combine(dir,name+".png"));enc.Save(stream);
            Assert(bmp.PixelWidth>300&&bmp.PixelHeight>200,"Render "+name);
        }
        Draw(win,"first-page");
        Draw(win.KeyDialog(),"api-key");
        Draw(new Alarm(new Plan{Job=Job.关机,Due=DateTime.Now.AddMinutes(3)},false,_=>{},true,true),"retry-warning");
        Assert(win.TestOpenPage()==7,"start at toolbox");
        ToolTests(dir,Assert,Draw);
        LanguageTests(dir,Assert);
        for(int i=0;i<8;i++){win.OpenForTest(i);Draw(win,"page"+i);}
        var now=DateTime.Now;
        for(int i=0;i<4;i++)sample.Notes.Add(new Memo{Title=new[]{"核对今天的发货清单","复核下周的工作安排","回复现场进度","整理参考资料"}[i],Group=i,When=now.Date.AddDays(i%2).AddHours(18),AllDay=i%2!=0,Repeat=new[]{Pattern.每天,Pattern.每周,Pattern.每月,Pattern.仅一次}[i]});
        win.OpenForTest(6);Draw(win,"board");Draw(win.NoteEditor(null,1),"memo");
        Draw(win.ImportWindow(),"import");
        sample.Plans.Add(new Plan{Job=Job.提醒,Name="小组例会",Start=now,Due=now,Enabled=true,Repeat=Pattern.每年});
        win.OpenForTest(1);Draw(win,"calendar");
        Draw(win.Editor(sample.Plans.Last(),true),"annual");
        var a=sample.Plans[0];
        a.Arm(now);
        sample.Plans.Add(new Plan{Name="重启电脑",Job=Job.重启,Start=DateTime.Today.AddHours(12),Repeat=Pattern.每周});
        sample.Plans.Add(new Plan{Name="周五下班",Job=Job.锁屏,Start=DateTime.Today.AddHours(18),Repeat=Pattern.每周,Days=16});
        win.OpenForTest(0);Draw(win,"three");
        Draw(win.Protection(a),"guard");var editor=win.Editor(null);Draw(editor,"edit");
        static IEnumerable<System.Windows.DependencyObject> Nodes(System.Windows.DependencyObject e){
            yield return e;
            for(int i=0;i<VisualTreeHelper.GetChildrenCount(e);i++)
                foreach(var c in Nodes(VisualTreeHelper.GetChild(e,i)))yield return c;
        }
        string[] Choices(Window w)=>Nodes((FrameworkElement)w.Content).OfType<Button>().Select(b=>System.Windows.Automation.AutomationProperties.GetName(b)).ToArray();
        Assert(win.Title=="私人定制","product name");
        var note=win.NoteEditor(sample.Notes[0],0);
        Draw(note,"timed-memo");
        Assert(new[]{"时间点","全天","仅一次","每周","每月","上午","下午"}.All(Choices(note).Contains)&&!Choices(note).Contains("每天"),"memo time, date and repeat choices");
        win.OpenForTest(6);
        Assert(new[]{"四象限","列表","全部","今日","本周","本月"}.All(Choices(win).Contains),"memo top filters");
        Draw(win.MemoAlert(sample.Notes[0],now),"memo-alert");
        var calNames=new[]{"我的日历","QQ 好友生日","节假日日历","其他订阅日历","校园安排"};
        var sources=calNames.Select((s,i)=>QqCalendar.Describe(new Uri("https://dav.qq.com/h/"+i+"/"),s)).ToArray();
        List<QqSource>? selected=null;
        var picker=Shell.SourcePicker(sources,list=>selected=list);
        Draw(picker,"sources");
        var boxes=Nodes((FrameworkElement)picker.Content).OfType<CheckBox>().ToArray();
        Assert(boxes.Length==5&&boxes[0].IsChecked==true&&boxes.Count(b=>b.IsChecked==true)==1,"calendar picker checked state");
        var button=Nodes((FrameworkElement)picker.Content).OfType<Button>().Single(x=>System.Windows.Automation.AutomationProperties.GetName(x)=="预览所选日程");
        boxes[0].IsChecked=false;
        Assert(!button.IsEnabled,"picker disables empty import");
        boxes[4].IsChecked=true;
        button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Assert(selected?.Count==1&&selected[0].Title==calNames[4],"manual choice replaces defaults");
        sample.QQ=QQOptions.For("example@qq.com","not-a-real-code");
        Draw(win.ImportWindow(),"import-saved");
        sample.Mail=new MailOptions{Account="example@163.com",Receiver=sample.QQ.Address,Host="smtp.163.com"};
        sample.Mail.SetSecret("fixture-only");
        win.OpenForTest(5);Draw(win,"mail-saved");
        var actions=Choices(editor);
        Assert(new[]{"关机","重启","锁屏","仅一次","每天","每周","倒计时","3 分钟","5 分钟","15 分钟","上午","下午"}.All(actions.Contains),"power editor offers requested actions, repeats, leads and meridiem");
        Assert(!new[]{"休眠","睡眠","注销","工作日","每年","每月","30 秒","1 分钟","10 分钟"}.Any(actions.Contains),"power editor excludes old options");
        var dates=win.Editor(null,true);
        Draw(dates,"date");
        Assert(new[]{"每周","每月","每年"}.All(Choices(dates).Contains)&&!new[]{"仅一次","每天","工作日"}.Any(Choices(dates).Contains),"agenda weekly monthly yearly only");
        var idle=new Plan{Name="自动锁屏",Job=Job.锁屏,Repeat=Pattern.空闲,IdleMinutes=17};
        Draw(win.Editor(idle),"idle-lock");
        idle.Arm(now);sample.Plans.Clear();sample.Plans.Add(idle);win.OpenForTest(0);Draw(win,"idle-home");
        sample.Plans.Clear();sample.Plans.Add(a);
        Draw(win.MonitorSheet(new[]{new DesktopScreen("外接显示器","DISPLAY1","test",5,new IntPtr(1))}),"monitor-test");
        win.OpenForTest(7);
        Assert(new[]{"屏幕录制","提取文字","开始截图","截图翻译"}.All(Choices(win).Contains)&&
            !new[]{"关闭本地屏幕","开启屏幕","Windows 自带截图工具","滚动截图","运行记录"}.Any(Choices(win).Contains),"toolbox has only capture and four tools");
        win.OpenForTest(0);
        Assert(new[]{"关闭本地屏幕","开启屏幕","提醒设置"}.All(Choices(win).Contains),"monitor is under shutdown guard");
        var import=win.ImportWindow();
        Draw(import,"import");
        Assert(Choices(import).Contains("QQ 邮箱直连")&&Choices(import).Contains("本地 .ics 文件"),"QQ and file import entries");
        var item=sample.Plans[0];item.SetDue(now.AddMinutes(25),now,true);item.AutoDelays=2;
        win.OpenForTest(0);Draw(win,"deferred");
        a.SetDue(now.AddMinutes(5),now);
        Draw(new Alarm(a,true,_=>throw new Exception()),"alert");
        Version16(dir,Assert,Draw,Choices);
        output.WriteLine("PASS "+passed+" total");
        return 0;
    }
    static partial void Tests(Action<bool,string> check);
}
public sealed partial class Shell
{
    internal int TestOpenPage()=>page;
    internal void OpenForTest(int p) { if(!simulated)throw new InvalidOperationException();Navigate(p); }
}
