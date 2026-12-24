using System.Windows.Automation;
namespace QingTime;

internal class Sheet : Window
{
    public readonly StackPanel Form=V();
    protected readonly Button Cross;
    protected readonly TextBlock SheetTitle;
    public Sheet(string title,string icon,double width,bool popup=false)
    {
        Title=title; Language=System.Windows.Markup.XmlLanguage.GetLanguage("zh-CN"); FontFamily=Ya; FontSize=14; Foreground=B(Ink);
        WindowStartupLocation=popup?WindowStartupLocation.CenterScreen:WindowStartupLocation.CenterOwner;
        WindowStyle=WindowStyle.None;ResizeMode=ResizeMode.NoResize;AllowsTransparency=true;
        ShowInTaskbar=popup;Topmost=popup;Background=Brushes.Transparent;
        SizeToContent=SizeToContent.WidthAndHeight; UseLayoutRounding=true;
        TextOptions.SetTextFormattingMode(this,TextFormattingMode.Display);
        var titleBar=Cols(-1,0,-1);
        titleBar.Background=Brushes.Transparent;
        titleBar.MouseLeftButtonDown+=(_,e)=>{if(e.LeftButton==MouseButtonState.Pressed)DragMove();};
        IconBox(icon,Blue,"#E6F1FF",36).M(0,0,11).Into(titleBar);
        SheetTitle=T(title,19,Ink,true).Into(titleBar,1);
        Cross=Mini("x","关闭",Close,Muted,18,34).M(0,0,-5);
        Cross.Into(titleBar,2);
        var stack=V(titleBar.M(0,0,0,20),Form);
        var panel=Box(stack,White,18,24,"#D6E5FA");
        panel.Background=Grad("#F3F8FF","#FFFFFF",82);
        panel.Width=width;panel.Effect=Shadow(21,5,.23,"#123261");
        var host=new Viewbox{Child=panel,Stretch=Stretch.Uniform,StretchDirection=StretchDirection.DownOnly,
            MaxHeight=SystemParameters.WorkArea.Height-36,MaxWidth=SystemParameters.WorkArea.Width-36,Margin=new(16)};
        Content=host;
        PreviewKeyDown+=(_,e)=>{if(e.Key==Key.Escape){e.Handled=true;Close();}};
    }
}
public sealed partial class Shell
{
    static Grid Selector(string[] items,int initial,Action<int> pick)
    {
        var grid=Cols(items.Select(x=>0d).ToArray());
        void Draw(int which){
            grid.Children.Clear();
            for(int i=0;i<items.Length;i++){
                int index=i;
                var b=Btn(items[i],()=>{pick(index); Draw(index);},i==which?"main":"plain","",double.NaN,34,13);
                b.Padding=new(1,0,1,0);b.M(2).Into(grid,i);
            }
        }
        Draw(initial);return grid;
    }
    static FrameworkElement Well(UIElement e)=>Box(e,"#EAF1FB",11,3);
    static TextBox Number(int initial,string label,int max=2)
    {
        var entry=Input(initial.ToString("00"),label,max);
        entry.FontFamily=Num;entry.FontSize=23;entry.Height=44;entry.FontWeight=FontWeights.SemiBold;
        entry.HorizontalContentAlignment=HorizontalAlignment.Center;
        entry.TextAlignment=TextAlignment.Center;
        entry.Padding=new(2,0,2,0);
        entry.PreviewTextInput+=(_,e)=>e.Handled=!e.Text.All(char.IsAsciiDigit);
        entry.LostKeyboardFocus+=(_,_)=>{if(int.TryParse(entry.Text,out var n))entry.Text=n.ToString("00");};
        return entry;
    }
    static Grid Stepper(TextBox entry,Func<int> maximum,Func<int>? minimum=null)
    {
        void Shift(int dir)
        {
            int.TryParse(entry.Text,out var current);var min=minimum?.Invoke()??0;long limit=(long)maximum()+1-min;
            entry.Text=(maximum()>9999?Math.Clamp((long)current+dir,min,int.MaxValue):min+((current-min+dir+limit)%limit)).ToString("00");
        }
        var grid=Cols(29,0,29);
        Mini("prev","减少",()=>Shift(-1),Muted,15,28).Into(grid);
        entry.Into(grid,1);
        Mini("next","增加",()=>Shift(1),Muted,15,28).Into(grid,2);
        grid.PreviewMouseWheel+=(_,e)=>{Shift(Math.Sign(e.Delta));e.Handled=true;};
        entry.PreviewKeyDown+=(_,e)=>{if(e.Key==Key.Up||e.Key==Key.Down){Shift(e.Key==Key.Up?1:-1);e.Handled=true;}};
        return grid;
    }
    internal Window Editor(Plan? existing,bool reminder=false)
    {
        reminder=existing?.Reminder??reminder;
        var plan=existing?.Copy()??new Plan{ Name=reminder?"":"定时关机",Enabled=true,Job=reminder?Job.提醒:Job.关机,
            Repeat=reminder?Pattern.每周:Pattern.每天, Days=reminder?1<<(((int)day.DayOfWeek+6)%7):31, Start=reminder?day.Date.AddHours(9):DateTime.Today.AddHours(23.5)};
        if(existing==null&&reminder&&day.Date==DateTime.Today){
            var t=DateTime.Now.AddMinutes(15);
            plan.Start=t.Date.AddHours(t.Hour).AddMinutes(t.Minute);
            plan.Days=1<<(((int)t.DayOfWeek+6)%7);
        }
        var modal=new Sheet((existing==null?"添加":"编辑")+(reminder?"日程提醒":"电源计划"),reminder?"date":"clock",518);
        var form=modal.Form;
        var name=Input(plan.Name,reminder?"日程内容":"计划名称",reminder?80:30);
        var active=Switch(plan.Enabled,v=>plan.Enabled=v,reminder?"启用日程提醒":"启用此计划");
        var first=Cols(0,98);
        Field(reminder?"日程内容":"计划名称",name).Into(first);
        V(T("启用",13,Muted).Align(),active.Align().M(0,14,0,7)).Align(HorizontalAlignment.Right).M(0,0,5).Into(first,1);
        first.Into(form);
        var timed=V();var idle=V();var hint=Wrap("",12);
        var minutes=Number(plan.IdleMinutes,"空闲分钟",10);
        var idleDelay=Stepper(minutes,()=>int.MaxValue-1,()=>1);
        var idleHeader=Cols(-1,164,0);
        T("键鼠连续空闲",14,Ink,true).M(0,0,15).Into(idleHeader);
        idleDelay.Into(idleHeader,1);
        T("分钟后锁屏",14,Muted).M(14).Into(idleHeader,2);
        Card(idleHeader,14).M(0,18).Into(idle);
        var remote=Cols(0,-1);
        V(T("远程控制期间暂停自动锁屏",14,Ink,true),
            Wrap("识别到远控时暂停。只看画面时可手动暂停一小时。",12).M(0,5)).M(0,0,13).Into(remote);
        Switch(plan.PauseForRemote,v=>plan.PauseForRemote=v,"远程控制期间暂停自动锁屏").Into(remote,1);
        remote.M(0,19).Into(idle);
        void Mode(){
            bool locking=plan.Job==Job.锁屏;
            hint.Foreground=B(Muted);
            hint.Text=locking?"键盘或鼠标有操作时重新计时，锁屏后后台程序继续运行。":
                reminder?"到点弹窗提醒，可选择 10 分钟后再提醒。":
                (db.Guard?"检测到键鼠操作会顺延 20 分钟。":"防误关机已关闭。")+
                (plan.Job==Job.关机&&db.RetryBlockedShutdown?"关机受阻后可能强制重试，请保存文件。":"");
            idle.Visibility=locking?Visibility.Visible:Visibility.Collapsed;
            timed.Visibility=locking?Visibility.Collapsed:Visibility.Visible;
        }
        if(!reminder){
            var allowed=new[]{Job.关机,Job.重启,Job.锁屏};
            string[] jobs=allowed.Select(j=>j.ToString()).ToArray();
            if(!allowed.Contains(plan.Job)){plan.Job=Job.关机;name.Text="定时关机";}
            Field("执行动作",Well(Selector(jobs,Array.IndexOf(allowed,plan.Job),i=>{
                if(name.Text is "晚间关机" or "定时关机"||jobs.Contains(name.Text)) name.Text=jobs[i];
                plan.Job=allowed[i];Mode();
            }))).M(0,14).Into(form);
        }
        timed.Into(form);idle.Into(form);Mode();
        var choices=reminder?new[]{Pattern.每周,Pattern.每月,Pattern.每年}:new[]{Pattern.仅一次,Pattern.每天,Pattern.每周,Pattern.倒计时};
        if(!choices.Contains(plan.Repeat)){
            if(reminder)Wrap("此旧日程原为「"+plan.Repeat+"」，不重新选择则保留。",12,Teal).M(0,9).Into(timed);
            else plan.Repeat=Pattern.每天;
        }
        var extra=V();
        var hh=Number(plan.Start.Hour,"小时");var mm=Number(plan.Start.Minute,"分钟");var ss=Number(0,"秒");
        var date=new DatePicker{DisplayDateStart=new DateTime(1900,1,1),DisplayDateEnd=new DateTime(2199,12,31),SelectedDate=plan.Start.Date,Height=34,FontSize=14,Padding=new(6,3,3,2),Background=B(White),BorderBrush=B(Line)};
        var caption=T("",13,Muted);
        var dateLabel=T("",13,Muted).M(0,0,0,7);var datePanel=V(dateLabel,date).M(0,12);
        var tm=Cols(0,15,0,15,0);Stepper(hh,()=>plan.Repeat==Pattern.倒计时?99:12,()=>plan.Repeat==Pattern.倒计时?0:1).Into(tm);
        bool pm=plan.Start.Hour>=12;
        var half=Well(Selector(new[]{"上午","下午"},pm?1:0,i=>pm=i==1)).Sized(126);
        var head=Cols(0,-1);caption.Into(head);half.Into(head,1);
        var lunar=Well(Selector(new[]{"公历每年","农历每年"},plan.Lunar?1:0,i=>plan.Lunar=i==1)).M(0,9);
        var lunarHint=T("",12,Teal).M(0,6);
        void UpdateLunar(){var d=date.SelectedDate;lunarHint.Text=d.HasValue?Luna.Full(d.Value):"";}
        date.SelectedDateChanged+=(_,_)=>UpdateLunar();UpdateLunar();
        T(":",21,Muted,true,true).Align().Into(tm,1);
        Stepper(mm,()=>59).Into(tm,2);
        T(":",21,Muted,true,true).Align().Into(tm,3);
        Stepper(ss,()=>59).Into(tm,4);
        var week=Cols(0,0,0,0,0,0,0);
        void Days(){
            week.Children.Clear();
            for(int i=0;i<7;i++){
                int bit=1<<i;
                Btn("周"+"一二三四五六日"[i],()=>{plan.Days^=bit;Days();},(plan.Days&bit)!=0?"soft":"muted","",58,33,13).Into(week,i);
            }
        }
        void UpdateMode(Pattern mode,bool firstLoad=false)
        {
            var prev=plan.Repeat; plan.Repeat=mode;extra.Children.Clear();
            dateLabel.Text=mode==Pattern.每月?"首次日期（没有对应日期的月份跳过）":mode==Pattern.仅一次?"日期":"开始日期";
            if(mode is Pattern.仅一次 or Pattern.每月 || reminder)datePanel.Into(extra);
            half.Visibility=mode==Pattern.倒计时?Visibility.Collapsed:Visibility.Visible;
            if(mode==Pattern.每年){lunar.Into(extra);lunarHint.Into(extra);}
            if(mode==Pattern.每周){Days();week.M(0,10).Into(extra);}
            if(mode==Pattern.倒计时){
                hh.Text=(plan.Duration/3600).ToString("00");mm.Text=(plan.Duration/60%60).ToString("00");ss.Text=(plan.Duration%60).ToString("00");
            } else if(firstLoad||prev==Pattern.倒计时){
                hh.Text=plan.Start.ToString("hh");mm.Text=plan.Start.ToString("mm");ss.Text=plan.Start.ToString("ss");
            }
            caption.Text=(mode==Pattern.倒计时?"倒计时长度":reminder?"提醒时间":"执行时间")+"  ·  时 / 分 / 秒";
        }
        var opt=Selector(choices.Select(x=>x.ToString()).ToArray(),Array.IndexOf(choices,plan.Repeat),i=>UpdateMode(choices[i]));
        Field("重复方式",Well(opt)).M(0,14).Into(timed);extra.Into(timed);UpdateMode(plan.Repeat,true);
        head.M(0,10,0,5).Into(timed);tm.Into(timed);
        if(!reminder){
            int[] lead={180,300,900};
            Field("提前弹窗提醒",Well(Selector(lead.Select(Fmt.Lead).ToArray(),Array.IndexOf(lead,plan.Lead),i=>plan.Lead=lead[i]))).M(0,14).Into(timed);
        }
        hint.M(0,13).Into(form);
        void Error(string msg){hint.Text=msg;hint.Foreground=B(Red);}
        var feet=Cols(0,-1,-1);
        void Commit(){
            var now=DateTime.Now;
            if(string.IsNullOrWhiteSpace(name.Text)){Error(reminder?"请填写日程内容":"请填写计划名称");name.Focus();return;}
            if(plan.Job==Job.锁屏){
                if(!int.TryParse(minutes.Text,out int mins)||mins<1){Error("请输入大于 0 的整数分钟。");return;}
                plan.IdleMinutes=mins;plan.Repeat=Pattern.空闲;
            }else{
                bool span=plan.Repeat==Pattern.倒计时;
                if(!int.TryParse(hh.Text,out int h)||!int.TryParse(mm.Text,out int m)||!int.TryParse(ss.Text,out int s)
                    || h<(span?0:1)||h>(span?99:12)||m<0||m>59||s<0||s>59){Error("请输入有效的时、分、秒。");return;}
                if(plan.Repeat==Pattern.每周&&plan.Days==0){Error("请至少选择一天。");return;}
                var start=extra.Children.Count>0&&(plan.Repeat is Pattern.每月 or Pattern.仅一次 || reminder)? date.SelectedDate : now.Date;
                if(!start.HasValue){Error("请选择日期。");return;}
                if(!span)plan.Start=start.Value.Date.AddHours(Fmt.Hour24(h,pm)).AddMinutes(m).AddSeconds(s);
                if(plan.Repeat!=Pattern.每年)plan.Lunar=false;
                if(plan.Lunar&&!Luna.Valid(plan.Start)){Error("农历每年提醒支持 1901 至 2100 年内的农历日期。");return;}
                if(plan.AllDay&&plan.Start.TimeOfDay!=TimeSpan.FromHours(9))plan.AllDay=false;
                if(span){plan.Duration=3600*h+60*m+s;if(plan.Duration<10){Error("倒计时最少 10 秒。");return;}}
            }
            plan.Name=name.Text.Trim();
            plan.Enabled=active.IsChecked==true;
            if(plan.Enabled){
                if(!plan.Arm(now)){Error("请设置将来的执行时间。");return;}
                if(!reminder&&plan.Due<now.AddSeconds(10)){Error("请至少预留 10 秒用于关机提醒。");return;}
                if(!CheckConflict(plan))return;
            }else plan.SetDue(default,now);
            if(existing==null)db.Plans.Add(plan);
            else {
                var i=db.Plans.IndexOf(existing);
                if(i<0){Error("原计划已被删除。");return;}
                EndAlert(existing);db.Plans[i]=plan;
            }
            if(plan.IdleLock)RefreshIdle(plan,now);
            if(reminder){day=plan.Enabled?plan.Due.Date:plan.Start.Date;month=new(day.Year,day.Month,1);}else selected=plan.Id;
            db.Record(plan.Name,plan.Enabled?"已保存 · "+(plan.IdleLock?plan.Clock+"后锁屏":Fmt.Time(plan.Due)):"已保存，未启用");
            bool saved=Save();modal.Close();Navigate(reminder?1:0);
            if(saved)Toast(plan.Enabled?"已启用 · "+(plan.IdleLock?"空闲 "+plan.Clock:Fmt.Time(plan.Due))+" "+plan.Job:"计划已保存，当前未启用");
        }
        Btn("取消",modal.Close,"muted","",86,40).Into(feet,1);
        Btn(reminder?"保存日程":"保存计划",Commit,"main","check",130,40).M(12).Into(feet,2);
        feet.M(0,18).Into(form);
        if(reminder)modal.Loaded+=(_,_)=>name.Focus();
        return modal;
    }
    void EditPlan(Plan? p,bool reminder=false)
    {
        if(p?.Instances is { Count:>0 }){ ImportedSeries(p); return; }
        var w=Editor(p,reminder);w.Owner=this;w.ShowDialog();
    }
}
