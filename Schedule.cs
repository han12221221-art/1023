global using System;
global using System.Linq;
global using System.IO;
global using System.Collections.Generic;
global using System.Threading.Tasks;
global using System.Globalization;
global using System.Windows;
global using System.Windows.Controls;
global using System.Windows.Controls.Primitives;
global using System.Windows.Media;
global using System.Windows.Input;
global using System.Windows.Threading;
global using System.Text.Json;
global using static QingTime.Ui;
using System.Text.Json.Serialization;

namespace QingTime;

public enum Job { 关机, 重启, 睡眠, 休眠, 锁屏, 注销, 提醒 }
public enum Pattern { 每天, 工作日, 每周, 仅一次, 倒计时, 每月, 每年, 空闲 }
public enum Response { Hide, Later1, Later2, Skip }
public enum Notice { Show, Close, LastMinute, Reminder, Power, Skip, Failure, Deferred }

public sealed class Plan
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = "晚间关机";
    public Job Job { get; set; } = Job.关机;
    public Pattern Repeat { get; set; } = Pattern.每天;
    public int Days { get; set; } = 31;
    public DateTime Start { get; set; } = DateTime.Today.AddHours(23.5);
    public int Duration { get; set; } = 3600;
    public int IdleMinutes {get;set;}=15;
    public bool PauseForRemote {get;set;}=true;
    [JsonIgnore] public bool IdleLock => Job==Job.锁屏 && Repeat==Pattern.空闲;
    public int Lead { get; set; } = 300;
    public bool Enabled { get; set; }
    public DateTime Due { get; set; }
    public DateTime Ready { get; set; }
    public int Hold { get; set; }
    public bool ReviewBeforeStart { get; set; }
    public double CycleSeconds {get;set;}
    [JsonIgnore] public double ProgressSpan=>IdleLock?IdleMinutes*60d:
        CycleSeconds>0?CycleSeconds:Math.Max(1,(Due-Ready).TotalSeconds);
    public double FractionLeft(DateTime now) => !Enabled||ReviewBeforeStart||IdleLock&&Paused?0:
        Math.Clamp((Paused?Hold:(Due-now).TotalSeconds)/ProgressSpan,0,1);
    public bool Changed { get; set; }
    public bool Silent { get; set; }
    public bool Lunar { get; set; }
    public string ImportKey { get; set; }="";
    public string Detail { get; set; }="";
    public bool AllDay { get; set; }
    public List<DateTime>? Instances { get; set; }
    public int AutoDelays { get; set; }
    public DateTime? LastDone { get; set; }
    [JsonIgnore] public bool Reminder => Job == Job.提醒;
    [JsonIgnore] public bool Single => Instances==null && Repeat is Pattern.仅一次 or Pattern.倒计时;
    [JsonIgnore] public bool Paused => ReviewBeforeStart||Hold>0;
    [JsonIgnore] public bool Opened, Sounded;
    [JsonIgnore] public int Serial;
    [JsonIgnore] public string Clock => IdleLock?IdleMinutes+" 分钟":Repeat == Pattern.倒计时 ? Fmt.Span(Duration) : Fmt.Clock(Start,Start.Second!=0);
    [JsonIgnore] public string Rule => IdleLock?"键鼠空闲后自动锁屏":Instances!=null?"导入的重复日程":Repeat switch {
        Pattern.每周 => "每周" + string.Join("、",Enumerable.Range(0,7).Where(i=>(Days & 1<<i)!=0).Select(i=>"一二三四五六日"[i])),
        Pattern.每月 => $"每月 {Start.Day} 日",
        Pattern.每年 => Lunar?"每年农历"+Luna.Short(Start):Start.ToString("每年 M月d日"),
        Pattern.仅一次 => Start.ToString("MM月dd日"),
        _ => Repeat.ToString()
    };
    public Plan Copy() => (Plan)MemberwiseClone();
    public bool FallsOn(DateTime day)
    {
        if(Instances is {Count:>0} items){
            int i=items.BinarySearch(day.Date);
            if(i<0)i=~i;
            return i<items.Count && items[i].Date==day.Date;
        }
        return day.Date >= Start.Date && (Repeat switch {
        Pattern.每天 => true,
        Pattern.工作日 => day.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday),
        Pattern.每周 => (Days & (1 << (((int)day.DayOfWeek + 6) % 7))) != 0,
        Pattern.每月 => day.Day == Start.Day,
        Pattern.每年 => Lunar ? Luna.Same(Start,day) : day.Month==Start.Month && day.Day==Start.Day,
        _ => day.Date == Start.Date
    });
    }
    public DateTime OnDay(DateTime d)
    {
        if(Instances==null)return d.Date+Start.TimeOfDay;
        int i=Instances.BinarySearch(d.Date);
        return Instances[i<0?~i:i];
    }
    public DateTime Next(DateTime after)
    {
        if(Instances!=null){
            var index=Instances.BinarySearch(after);
            index=index<0?~index:index+1;
            return index<Instances.Count?Instances[index]:default;
        }
        if(IdleLock)return AfterIdle(after);
        if (Repeat == Pattern.倒计时) return after.AddSeconds(Duration);
        if (Repeat == Pattern.仅一次) return Start > after ? Start : default;
        var d = after.Date < Start.Date ? Start.Date : after.Date;
        for (int i=0;i<(Repeat==Pattern.每年?(Lunar?36525:3000):370);i++,d=d.AddDays(1))
        {
            var at=d+Start.TimeOfDay;
            if(at>after && FallsOn(d)) return at;
        }
        return default;
    }
    public DateTime AfterIdle(DateTime from) =>
        from.AddMinutes(Math.Min(Math.Max(1,IdleMinutes),Math.Floor((DateTime.MaxValue-from).TotalMinutes)));
    public void SetDue(DateTime due,DateTime now,bool changed=false)
    {
        Due=due; Ready=now; Enabled=due!=default; Hold=0; ReviewBeforeStart=false;
        CycleSeconds=Enabled?Math.Max(1,(due-now).TotalSeconds):0;
        if(!changed)AutoDelays=0;
        Changed=changed; Silent=false; Opened=false; Sounded=false; Serial++;
    }
    public bool Arm(DateTime now) { SetDue(Next(now),now); LastDone=null; return Enabled; }
    public void Finish(DateTime now)
    {
        LastDone=Due;
        SetDue(Single ? default : Next(Due>now?Due:now),now);
    }
}

public sealed partial class Config
{
    public List<Plan> Plans { get; set; } = new() { new Plan() };
    public bool Guard { get; set; }=true;
    public bool Chime { get; set; }=true;
    public bool TrayClose { get; set; }=true;
    public int WorkMin { get; set; }=25;
    public int BreakMin { get; set; }=5;
    public DateTime StatsDay { get; set; }=DateTime.Today;
    public int Sessions { get; set; }
    public int Minutes { get; set; }
    public string DeepSeekSecret {get;set;}="";
    public string MonitorToken {get;set;}="";
    public int CaptureShortcut {get;set;}
    public QQOptions QQ {get;set;}=new();
    public MailOptions Mail { get; set; } = new();
    public DateTime LastNightMail {get;set;}
    public int ReminderMinute {get;set;}=23*60;
    public bool RetryBlockedShutdown {get;set;}=true;
    public List<Memo> Notes {get;set;}=new();
    public bool ReserveNight(DateTime now)
    {
        if(!Mail.Enabled||now.Hour*60+now.Minute!=ReminderMinute||LastNightMail.Date>=now.Date)return false;
        LastNightMail=now.Date;
        return true;
    }
    public DateTime LastPower { get; set; }
    public List<LogItem> History { get; set; }=new();
    public void Record(string title,string text)
    {
        History.Insert(0,new(DateTime.Now,title,text));
        if(History.Count>500) History.RemoveRange(500,History.Count-500);
    }
}
public record LogItem(DateTime At,string Title,string Text);

public static class Fmt
{
    public static string Span(double sec)
    {
        long n=(long)Math.Ceiling(Math.Max(0,sec));
        return $"{n/3600:00}:{n/60%60:00}:{n%60:00}";
    }
    public static string Half(DateTime d)=>d.Hour<12?"上午":"下午";
    public static int Hour12(int h)=>h%12==0?12:h%12;
    public static int Hour24(int h,bool pm)=>h%12+(pm?12:0);
    public static string Clock(DateTime d,bool seconds=false)=>Half(d)+" "+d.ToString(seconds?"hh:mm:ss":"hh:mm");
    public static string Stamp(DateTime d)=>d.ToString("yyyy-MM-dd ")+Clock(d,true);
    public static string Time(DateTime d) => (d.Date-DateTime.Today).Days switch {
        0=>"今天 "+Clock(d), 1=>"明天 "+Clock(d), _=>d.ToString("MM月dd日 ")+Clock(d)};
    public static string Lead(int s) => s>=60 ? $"{s/60} 分钟" : $"{s} 秒";
    public static string Left(Plan p, DateTime now) => Span(p.Paused?p.Hold:(p.Due-now).TotalSeconds);
}

// All state transitions run on the UI dispatcher. Nobody outside the scheduler
// is allowed to issue a power event. Persist the new cycle before dispatch.
public sealed class Engine
{
    readonly Config db;
    readonly Func<bool> save;
    public Action<Notice,Plan,string> Notify = (_,_,_)=>{};
    public Engine(Config db,Func<bool> save) { this.db=db; this.save=save; }
    public bool Current(Plan plan,int serial) => db.Plans.Contains(plan) && plan.Enabled && !plan.Paused && serial==plan.Serial;
    public void Change(Plan p,Response action,DateTime now,int serial,DateTime? original=null)
    {
        if(!Current(p,serial)) return;
        string log;
        switch(action) {
            case Response.Later1: case Response.Later2:
                var hours=action==Response.Later1 ? 1 : 2;
                p.SetDue((original??p.Due).AddHours(hours),now,true);
                log=$"本次延时 {hours} 小时，改为 {Fmt.Time(p.Due)}"; break;
            case Response.Skip: p.Finish(now); log="已取消本次"+p.Job; break;
            default: p.Silent=true; log="已关闭弹窗，仍按计划执行"; break;
        }
        db.Record(p.Name,log); save();
        Notify(Notice.Close,p,log);
    }
    public void Pause(Plan p,DateTime now)
    {
        if(!p.Enabled||p.Reminder||p.ReviewBeforeStart) return;
        if(p.IdleLock&&p.Paused)p.Arm(now);
        else if (p.Paused) {
            var total=p.ProgressSpan;
            p.SetDue(now.AddSeconds(p.Hold),now,true);
            p.CycleSeconds=total;
        }
        else {
            p.Hold=p.IdleLock?1:Math.Max(1,(int)Math.Ceiling((p.Due-now).TotalSeconds));
            p.Serial++; p.Opened=false;
        }
        db.Record(p.Name,p.Paused?"已暂停倒计时":"已恢复倒计时");
        save(); Notify(Notice.Close,p,"");
    }
    public void Tick(DateTime now, DateTime lastInput)
    {
        foreach(var p in db.Plans.Where(p=>p.Enabled&&!p.Paused&&!p.IdleLock&&(!p.Reminder||p.Due<=now)).OrderBy(p=>p.Due).ToArray())
        {
            if(!p.Enabled||p.Paused) continue;
            double seconds=(p.Due-now).TotalSeconds;
            if(p.Reminder) {
                if(seconds>0) continue;
                var at=p.Due;
                p.Finish(now);
                var fire=seconds>=-86400;
                db.Record(p.Name,fire?"日程提醒":"已跳过过期日程"); save();
                Notify(fire?Notice.Reminder:Notice.Skip,p,at.ToString("MM月dd日  ")+Fmt.Clock(at));
                continue;
            }
            if(seconds>900) continue;
            // Check recent activity at T-15 and continue through the warning.
            // Move the entire current occurrence, never the recurrence baseline.
            if(seconds>=-5 && db.Guard && lastInput>p.Ready.AddSeconds(2)
                && lastInput>=p.Due.AddMinutes(-30) && lastInput<=now)
            {
                var next=p.Due.AddMinutes(20);
                p.SetDue(next,now,true); p.AutoDelays++;
                string message="检测到键鼠操作，本次顺延 20 分钟至"+Fmt.Time(next);
                db.Record(p.Name,message);save();
                Notify(Notice.Deferred,p,message);
                continue;
            }
            if(seconds<=0) {
                if(!p.Opened || seconds < -5) { Skip(p,now,"错过提醒或执行时间，已跳过本次"); continue; }
                if(now<db.LastPower.AddMinutes(5)) { Skip(p,now,"与刚执行的电源任务冲突，已跳过本次"); continue; }
                var when=p.Due;
                p.Finish(now); db.LastPower=now;
                db.Record(p.Name,"准备向系统提交"+p.Job+"请求");
                if(!save()) { Notify(Notice.Failure,p,"无法保存任务状态，已阻止执行"); continue; }
                Notify(Notice.Power,p,Fmt.Stamp(when));
                continue;
            }
            if(seconds>p.Lead) continue;
            if(!p.Opened) {
                if(seconds<Math.Min(7,p.Lead) && !p.Silent) {
                    Skip(p,now,"提醒时间不足，已跳过本次"); continue;
                }
                p.Opened=true;
                if(!p.Silent) {
                    try { Notify(Notice.Show,p,""); }
                    catch { p.Opened=false; Skip(p,now,"无法显示提醒，已跳过本次"); continue; }
                }
            }
            if(!p.Sounded && seconds<=60) {
                p.Sounded=true; if(!p.Silent) Notify(Notice.LastMinute,p,"");
            }
        }
    }
    void Skip(Plan p,DateTime now,string text)
    {
        p.Finish(now); db.Record(p.Name,text); save(); Notify(Notice.Skip,p,text);
    }
}
