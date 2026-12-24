namespace QingTime;
// No power delegate, file persistence, SMTP connection or interactive desktop
// is involved in these scheduler tests. Pass --check <empty-report-directory>.
internal static partial class Verify
{
    static partial void Tests(Action<bool,string> check)
    {
        DateTime now=new(2026,12,18,20,0,0);  // Friday
        var cfg=new Config {Plans=new()};
        bool writable=true;
        var all=new List<Notice>();
        var engine=new Engine(cfg,()=>writable){Notify=(n,p,s)=>all.Add(n)};
        int Count(Notice n)=>all.Count(x=>x==n);
        Plan New(Pattern freq=Pattern.每天,Job job=Job.关机,int mins=60)
        {
            cfg.Plans.Clear();all.Clear();cfg.LastPower=default;cfg.Guard=true;writable=true;
            var p=new Plan{Repeat=freq,Start=now.AddMinutes(mins),Job=job,Days=17,Duration=600};
            cfg.Plans.Add(p);p.Arm(now);return p;
        }
        void Advance(DateTime at)=>engine.Tick(at,DateTime.MinValue);
        var a=New();var due=a.Due;
        check(!new Config().Plans.Any(x=>x.Enabled),"fresh installation does not schedule power actions");
        Advance(due.AddSeconds(-301));check(!all.Any(),"before popup");
        Advance(due.AddMinutes(-5));Advance(due.AddSeconds(-299));check(Count(Notice.Show)==1,"five minute notice once");
        Advance(due.AddSeconds(-270));check(a.Enabled && a.Due==due,"no 30 second automatic cancellation");
        Advance(due.AddSeconds(-60));Advance(due.AddSeconds(-55));check(Count(Notice.LastMinute)==1,"one last minute notice");
        Advance(due);Advance(due.AddSeconds(1));check(Count(Notice.Power)==1&&a.Due==due.AddDays(1),"unattended execution exactly once");
        a=New();Advance(due.AddMinutes(-5));var serial=a.Serial;
        engine.Change(a,Response.Hide,due.AddMinutes(-4),serial);Advance(due.AddMinutes(-2));Advance(due);
        check(Count(Notice.Show)==1&&Count(Notice.Power)==1,"cross dismisses reminder without cancelling plan");
        a=New();Advance(due.AddMinutes(-5));serial=a.Serial;
        engine.Change(a,Response.Skip,due.AddMinutes(-2),serial);Advance(due);
        check(a.Due==due.AddDays(1)&&Count(Notice.Power)==0,"only skip current daily occurrence");
        engine.Change(a,Response.Later2,due,serial);
        check(a.Due==due.AddDays(1),"stale popup cannot defer next occurrence");
        a=New(Pattern.仅一次);Advance(due.AddMinutes(-1));engine.Change(a,Response.Skip,due.AddSeconds(-10),a.Serial);Advance(due);
        check(!a.Enabled&&Count(Notice.Power)==0,"cancel one-shot");
        a=New();engine.Tick(due.AddMinutes(-15),due.AddMinutes(-16));
        check(a.Due==due.AddMinutes(20)&&Count(Notice.Deferred)==1,"at T-15 recent activity defers this occurrence");
        engine.Tick(due.AddMinutes(4),due.AddMinutes(4));
        check(a.Due==due.AddMinutes(20),"wait for next check");
        engine.Tick(due.AddMinutes(5),due.AddMinutes(4));
        check(a.Due==due.AddMinutes(40)&&a.AutoDelays==2,"second busy check defers another 20 minutes");
        engine.Tick(due.AddMinutes(25),due.AddMinutes(4));
        check(a.AutoDelays==2,"continuous idle time releases guard");
        Advance(due.AddMinutes(35));
        check(Count(Notice.Show)==1,"countdown after idle");
        engine.Tick(due.AddMinutes(38),due.AddMinutes(38));
        check(a.Due==due.AddMinutes(60)&&Count(Notice.Power)==0&&!a.Opened,"move during countdown withdraws power and rearms");
        Advance(a.Due.AddMinutes(-5));Advance(a.Due);
        check(Count(Notice.Power)==1&&a.Due==due.AddDays(1)&&a.AutoDelays==0,"after retries returns to original daily time");
        a=New();Advance(due.AddMinutes(-5));engine.Tick(due,due.AddMilliseconds(-10));
        check(a.Due==due.AddMinutes(20)&&Count(Notice.Power)==0,"input on final tick takes priority");
        a=New();a.Lead=900;Advance(due.AddMinutes(-15));check(Count(Notice.Show)==1,"15 minute popup");
        a=New();a.Lead=180;Advance(due.AddMinutes(-4));Advance(due.AddMinutes(-3));check(Count(Notice.Show)==1,"3 minute popup");
        a=New();cfg.Guard=false;engine.Tick(due.AddMinutes(-9),due.AddMinutes(-10));check(a.Due==due,"activity guard may be disabled");
        foreach(var choice in new[]{Response.Later1,Response.Later2}){
            a=New();Advance(due.AddSeconds(-270));var target=due.AddHours(choice==Response.Later1?1:2);
            engine.Change(a,choice,due.AddSeconds(-250),a.Serial);Advance(due);
            check(a.Due==target&&a.Changed&&Count(Notice.Power)==0,"defer original due time "+choice);
            var reload=JsonSerializer.Deserialize<Config>(JsonSerializer.Serialize(cfg))!;
            check(reload.Plans[0].Due==target&&reload.Plans[0].Changed,"deferral persists "+choice);
            Advance(target.AddMinutes(-5));Advance(target);
            check(a.Due==due.AddDays(1)&&Count(Notice.Power)==1,"recurrence keeps original wall clock "+choice);
        }
        a=New();Advance(due);
        check(Count(Notice.Power)==0&&Count(Notice.Skip)==1,"no action if the warning was missed");
        a=New();Advance(due.AddSeconds(-25));Advance(due.AddMinutes(3));
        check(Count(Notice.Power)==0,"wake after missed deadline");
        a=New(Pattern.倒计时);var at=a.Due;
        engine.Pause(a,at.AddSeconds(-210));Advance(at.AddHours(2));check(a.Hold==210&&Count(Notice.Power)==0,"pause freezes countdown");
        engine.Pause(a,at.AddHours(2));check(a.Due==at.AddHours(2).AddSeconds(210),"resume preserves seconds");
        Advance(a.Due.AddSeconds(-20));Advance(a.Due);
        check(!a.Enabled&&Count(Notice.Power)==1,"countdown spent");
        a=New();var b=new Plan{Start=due,Job=Job.重启};b.Arm(now);cfg.Plans.Add(b);
        Advance(due.AddSeconds(-45));Advance(due);
        check(Count(Notice.Power)==1&&Count(Notice.Skip)==1,"simultaneous power actions never happen together");
        a=New();b=new Plan{Start=due,Job=Job.锁屏};b.Arm(now);cfg.Plans.Add(b);
        Advance(due.AddMinutes(-3));engine.Change(a,Response.Skip,due.AddMinutes(-1),a.Serial);Advance(due);
        check(Count(Notice.Power)==1&&b.Enabled&&a.Enabled,"independent confirmation state");
        a=New();Advance(due.AddMinutes(-2));writable=false;Advance(due);
        check(Count(Notice.Failure)==1&&Count(Notice.Power)==0,"fail closed when state cannot be persisted");
        a=New(Pattern.仅一次,Job.提醒);Advance(due);Advance(due.AddSeconds(1));
        check(Count(Notice.Reminder)==1&&Count(Notice.Power)==0&&!a.Enabled,"agenda notice has no power capability");
        a=New(Pattern.每周,Job.提醒);Advance(due);
        check(a.Due==due.AddDays(3),"Fri to Mon weekly schedule");
        a=New(Pattern.每月);a.Start=new DateTime(2027,1,31,8,0,0);
        check(a.Next(a.Start)==a.Start.AddMonths(2),"skip months without selected date");
        a=New(Pattern.仅一次);check(!a.Arm(due.AddMinutes(1)),"reject stale one-shot");
        var stamp=new DateTime(2026,2,17,9,0,0);
        check(Luna.Short(stamp)=="正月初一"&&Luna.Cell(stamp,out _)=="春节","lunar new year 2026");
        a=New(Pattern.每年,Job.提醒);a.Lunar=true;a.Start=stamp;
        check(a.Next(stamp)==new DateTime(2027,2,6,9,0,0),"annual lunar offset");
        a.Start=new DateTime(2024,2,29,14,0,0);a.Lunar=false;
        check(a.Next(a.Start)==a.Start.AddYears(4),"solar leap birthday");
        check(Enumerable.Range(0,24).All(h=>Fmt.Hour24(Fmt.Hour12(h),h>=12)==h),"12h conversion roundtrip");
        check(Fmt.Clock(now.Date)=="上午 12:00"&&Fmt.Clock(now.Date.AddHours(12))=="下午 12:00","midnight noon notation");
        cfg.Mail.Enabled=true;
        check(!cfg.ReserveFailure(Job.关机,due.AddSeconds(-1)),"no mail before 9 pm");
        check(!cfg.ReserveFailure(Job.重启,due)&&!cfg.ReserveFailure(Job.锁屏,due),"only shutdown triggers failure mail");
        check(cfg.ReserveFailure(Job.关机,due),"first mail at 9 pm");
        var restored=JsonSerializer.Deserialize<Config>(JsonSerializer.Serialize(cfg))!;
        check(!restored.ReserveFailure(Job.关机,due.AddHours(2)),"no duplicates across restarts");
        check(!restored.ReserveFailure(Job.关机,due.Date.AddDays(1))&&restored.ReserveFailure(Job.关机,due.AddDays(1)),"new mail window next evening");
        CalendarTests(check);
        var timer=new Pomodoro();timer.Begin(false,25,now);timer.Toggle(now.AddMinutes(5));
        check(timer.Left(now.AddHours(2))==1200&&!timer.Tick(now.AddHours(3),cfg),"pomodoro holds remaining time");
        timer.Toggle(now.AddMinutes(45));
        check(timer.Tick(now.AddMinutes(65),cfg)&&cfg.Sessions==1&&cfg.Minutes==25,"pomodoro completion stats");
        timer.Begin(true,5,now);check(timer.Tick(now.AddMinutes(5),cfg)&&cfg.Sessions==1,"break does not count as work");
        var mail=new MailOptions{Host="smtp.example.org",Account="me@example.org",Receiver="debug@example.org"};
        mail.SetSecret("test-credential-only");
        check(mail.ReadSecret()=="test-credential-only"&&!JsonSerializer.Serialize(mail).Contains("test-credential-only"),"DPAPI round trip");
        var mime=mail.Message("测试邮件","这是一封单元测试邮件");
        check(mime.To.Count==1&&mime.TextBody.Contains("单元测试"),"construct test mail in memory");
        mail.Receiver="invalid address";
        bool rejected=false;try{mail.Check();}catch(ArgumentException){rejected=true;}
        check(rejected,"reject invalid mail address before sending");
    }
}
