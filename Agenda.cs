namespace QingTime;
public sealed partial class Shell
{
    DateTime day=DateTime.Today,month=new(DateTime.Today.Year,DateTime.Today.Month,1);
    FrameworkElement Agenda()
    {
        var g=Cols(369,14,0);
        var reminders=db.Plans.Where(p=>p.Reminder).ToList();
        var left=V();
        Card(left,17).Into(g);
        var title=Cols(0,-1,-1);
        T(month.ToString("yyyy 年 M 月"),17,Ink,true).Into(title);
        void Shift(int n){
            if((month.Year<=1900 && month.Month==1 && n<0)||(month.Year>=2199&&month.Month==12&&n>0))return;
            month=month.AddMonths(n);day=month;Navigate(1);
        }
        Mini("prev","上个月",()=>Shift(-1)).Into(title,1);
        Mini("next","下个月",()=>Shift(1)).Into(title,2);
        title.M(0,0,0,15).Into(left);
        var cal=new Grid{Height=386};
        for(int j=0;j<7;j++){cal.ColumnDefinitions.Add(new());cal.RowDefinitions.Add(new(){Height=j==0?new(32):new(1,GridUnitType.Star)});}
        int wd=0;
        foreach(var c in "一二三四五六日")T(c.ToString(),13,Muted).Align().Into(cal,wd++);
        int offset=((int)month.DayOfWeek+6)%7;
        for(int i=0;i<42;i++){
            if(month.Ticks+(long)(i-offset)*TimeSpan.TicksPerDay<new DateTime(1900,1,1).Ticks||
               month.Ticks+(long)(i-offset)*TimeSpan.TicksPerDay>=new DateTime(2200,1,1).Ticks){continue;}
            var date=month.AddDays(i-offset);
            bool today=date==DateTime.Today,sel=date==day;
            bool has=reminders.Any(p=>p.Enabled&&p.FallsOn(date));
            var b=Btn("",()=>{day=date;month=new(date.Year,date.Month,1);Navigate(1);},sel?"main":today?"soft":"plain","",44,53);
            var item=Rows(22,17,6);
            var other=date.Month!=month.Month;
            string lunar=Luna.Cell(date,out bool special);
            T(date.Day.ToString(),16,sel?White:today?Blue:!other?Ink:"#A8B6CB",sel||today,true).Align().Into(item);
            T(lunar,10.5,sel?"#EEF6FF":other?"#B1BED1":special?"#E35D40":Muted,special).Align().Into(item,0,1);
            if(has)Box(null,sel?White:Blue,3).Sized(5,5).Align().Into(item,0,2);
            b.Content=item;b.Tip(date.ToString("M月d日 dddd")+"  "+Luna.Short(date));b.Into(cal,i%7,1+i/7);
        }
        cal.Into(left);Rule().M(0,12,0,12).Into(left);
        var tools=Cols(0,-1);
        var current=T("",12,Muted);live.Add(now=>current.Text="此刻  ·  "+Luna.Hour(now)+"    蓝点表示有日程");
        H(Box(null,Blue,4).Sized(6,6).M(0,0,7),current).Into(tools);
        Btn("回到今天",()=>{day=DateTime.Today;month=new(day.Year,day.Month,1);Navigate(1);},"soft","",87,33,13).Into(tools,1);
        tools.Into(left);
        var right=Rows(-1,-1,0);
        var bar=Cols(0,-1);
        T(day==DateTime.Today?"今天  ·  "+day.ToString("M月d日"):day.ToString("M月d日  ddd"),18,Ink,true).Into(bar);
        T(day.ToString("yyyy年"),12,Muted).Into(bar,1);
        V(bar,T(Luna.Full(day),13,Muted).M(0,7)).M(0,4,0,17).Into(right);
        var actions=Cols(0,9,0);
        Btn("添加日程",()=>EditPlan(null,true),"main","plus",double.NaN,37,13).Into(actions);
        Btn("导入 QQ 日历",ImportDialog,"outline","download",double.NaN,37,13).Into(actions,2);
        actions.M(0,0,0,14).Into(right,0,1);
        var entries=reminders.Where(p=>p.FallsOn(day)).OrderBy(p=>p.OnDay(day)).ToList();
        var list=V();
        foreach(var p in entries){
            var c=Cols(0,-1,-1);
            var detail=V();
            var display=p.AllDay?"全天":Fmt.Clock(p.OnDay(day));
            var tag=p.Instances!=null?"重复日程":p.Lunar?"农历每年":p.Repeat.ToString();
            var rule=p.LastDone?.Date==day?"已提醒":p.Enabled?tag:p.LastDone==null?"已停用":"已完成";
            H(Ico("bell",14,p.Enabled?Blue:Muted).M(0,0,4),T(display,13,p.Enabled?Blue:Muted,true),T("  "+rule,11,Muted).Sized(71).Tip(p.Rule)).Into(detail);
            Wrap(p.Name,14,Ink).M(0,4).Into(detail);
            if(p.Detail!=""||p.ImportKey!="")T(p.Detail==""?"导入日程":p.Detail.Replace("\n"," "),11,Muted).M(0,4).Tip(p.Detail).Into(detail);
            detail.Into(c);
            Mini("edit","编辑日程",()=>EditPlan(p)).Into(c,1);
            Mini("trash","删除日程",()=>Delete(p)).Into(c,2);
            var row=Box(c,"#F3F8FF",11,11);row.M(0,0,0,9).Into(list);
        }
        if(entries.Count==0){
            var v=V(IconBox("date","#699DF5","#ECF5FF",57),
                T("这一天还没有日程",15,Ink,true).Align().M(0,16),
                T("选中日期，添加定时提醒",13,Muted).Align().M(0,7));
            v.Align().M(0,0,0,34).Into(right,0,2);
        }else Scroll(list).Into(right,0,2);
        Card(right,18).Into(g,2);
        return g;
    }
    FrameworkElement FocusPage()
    {
        var outer=Rows(0,16,90);
        var box=Cols(306,0);
        Card(box,15).Into(outer);
        var face=new Grid();
        var ring=new Dial(264,true,pom.Rest,pom.Running&&!pom.OnHold);
        ring.Into(face);
        var time=T("",39,pom.Rest?Teal:Blue,true,true).Align();
        var label=T(pom.OnHold?"已暂停":pom.Rest?"放松休息":pom.Running?"专注中":"准备专注",15,Muted).Align();
        V(time,label.M(0,4)).Align().Into(face);
        face.Into(box);
        var controls=V().Align(HorizontalAlignment.Stretch).M(11,0,22).Into(box,1);
        var mode=Well(Selector(new[]{"专注","休息"},pom.Rest?1:0,i=>{pom.Rest=i==1;Navigate(2);}));
        mode.IsEnabled=!pom.Running;mode.Into(controls);
        var pref=V();
        int duration=pom.Rest?db.BreakMin:db.WorkMin;
        void Set(int m){
            if(pom.Rest)db.BreakMin=m;else db.WorkMin=m;Save();Navigate(2);
        }
        var row=Cols(-1,0,-1);
        T(pom.Rest?"休息时长":"专注时长",14,Muted).Into(row);
        var alter=H(Mini("prev","减少 1 分钟",()=>Set(Math.Max(1,duration-1))),T(duration+" 分钟",15,Ink,true).Align().M(7,0,7),
                    Mini("next","增加 1 分钟",()=>Set(Math.Min(120,duration+1))));
        alter.Into(row,2);row.M(0,19,0,9).Into(pref);
        var choices=Cols(0,0,0,0);
        int k=0;
        foreach(int m in pom.Rest?new[]{5,10,15,20}:new[]{15,25,45,60}){
            Btn(m+" 分",()=>Set(m),duration==m?"soft":"muted","",67,34,13).Into(choices,k++);
        }
        choices.Into(pref);pref.IsEnabled=!pom.Running;pref.Into(controls);
        var actions=Cols(0,-1);
        Btn(pom.Running?pom.OnHold?"继续":"暂停":pom.Rest?"开始休息":"开始专注",()=>{
            if(!pom.Running)pom.Begin(pom.Rest,duration,DateTime.Now);else pom.Toggle(DateTime.Now);
            Navigate(2);
        },"main",pom.Running&&!pom.OnHold?"pause":"play",double.NaN,43,15).Into(actions);
        if(pom.Running)Btn("结束",()=>{pom.Reset();Navigate(2);},"soft","",73,43).M(10).Into(actions,1);
        actions.M(0,25).Into(controls);
        int last=-1;
        ring.Sample=now=>{
            double left=pom.Running?pom.Seconds(now):duration*60;
            int seconds=(int)Math.Ceiling(left);
            if(last!=seconds){
                last=seconds;
                time.FontSize=seconds>=6000?33:39;
                time.Text=$"{seconds/60:00}:{seconds%60:00}";
            }
            return DialState.Countdown(left,pom.Running?pom.Total:duration*60);
        };
        ring.Refresh(DateTime.Now);
        var stats=Cols(0,1,0);
        H(IconBox("focus"),T("今日专注",14,Muted).M(12,0,18),T(db.Sessions.ToString(),23,Ink,true,true),T("  轮",13,Muted)).Align().Into(stats);
        Box(null,Line).Sized(1,35).Align().Into(stats,1);
        H(IconBox("clock",Teal,"#E4F8F6"),T("累计时长",14,Muted).M(12,0,18),T(db.Minutes.ToString(),23,Ink,true,true),T("  分钟",13,Muted)).Align().Into(stats,2);
        Card(stats).Into(outer,0,2);
        return outer;
    }
}
