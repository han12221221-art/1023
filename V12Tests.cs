namespace QingTime;
internal static partial class Verify
{
    static void PersonalTests(Action<bool,string> check)
    {
        var now=new DateTime(2026,12,23,17,33,0);
        var old=JsonSerializer.Deserialize<Memo>("""{"Title":"早期版本备忘","Done":true,"Group":1}""")!;
        check(old.ForRange(0,now,true) is {At:null,Done:true}&&old.ForRange(1,now,true)==null,"undated old notes survive under All");
        var fresh=new Memo{Title="明天提交"};
        fresh.Schedule(now.AddDays(1),true,Pattern.仅一次);
        check(fresh.When==now.Date.AddDays(1)&&fresh.DueAt(now.Date.AddDays(1))==null,"all-day at date boundary never interrupts");
        check(fresh.ForRange(1,now,false)==null&&fresh.ForRange(2,now,false)!=null&&fresh.ForRange(3,now,false)!=null,"tomorrow is this week and this month but not today");
        fresh.Schedule(now.Date.AddDays(4),true,Pattern.仅一次);
        check(fresh.ForRange(2,now,false)!=null&&fresh.ForRange(2,now.AddDays(5),false)==null,"week runs Monday through Sunday");
        fresh.Schedule(new DateTime(2027,1,1),true,Pattern.仅一次);
        check(fresh.ForRange(3,now,false)==null&&fresh.ForRange(0,now,false)!=null,"next month excluded from month");
        fresh.Schedule(now,false,Pattern.仅一次);
        check(fresh.DueAt(now.AddSeconds(-1))==null&&fresh.DueAt(now)==now&&fresh.DueAt(now.AddMinutes(6))==null,"point-time popup and grace period");
        fresh.LastShown=now;
        check(fresh.DueAt(now.AddSeconds(1))==null,"memo alert shown once");
        fresh.SetDone(now,true);
        check(fresh.Done&&fresh.ForRange(1,now,true) is {Done:true},"complete one-time note");
        fresh.Schedule(now,false,Pattern.每天);
        check(!fresh.Done&&fresh.DueAt(now)==now,"reschedule clears old state");
        fresh.SetDone(now,true);
        check(fresh.DueAt(now)==null&&fresh.DueAt(now.AddDays(1))==now.AddDays(1)&&fresh.ForRange(1,now,false) is {Done:true},"complete today only");
        check(fresh.ForRange(0,now,false)?.At==now.AddDays(1)&&fresh.ForRange(1,now,true)?.At==now,"daily series projects one occurrence");
        var stored=JsonSerializer.Deserialize<Memo>(JsonSerializer.Serialize(fresh))!;
        check(stored.IsDone(now)&&!stored.IsDone(now.AddDays(1)),"per-day completion roundtrip");
        var draft=stored.Copy();
        draft.SetDone(now,false);
        check(!draft.IsDone(now)&&stored.IsDone(now),"draft completion isolated");
        fresh.Schedule(now,false,Pattern.每周);
        check(fresh.Occurs(now.AddDays(7))&&!fresh.Occurs(now.AddDays(6))&&!fresh.Occurs(now.AddDays(-7)),"weekly by weekday, starts on chosen date");
        check(fresh.ForRange(2,now.AddDays(3),false)?.At==now&&fresh.ForRange(2,now.AddDays(5),false)?.At==now.AddDays(7),"weekly selector retains earlier occurrence and projects next week");
        var last=new DateTime(2027,1,31,23,59,0);
        fresh.Schedule(last,false,Pattern.每月);
        check(!fresh.Occurs(last.AddMonths(1))&&fresh.ForRange(0,last.AddDays(1),false)?.At==last.AddMonths(2)&&fresh.ForRange(3,last.AddDays(1),false)==null,"monthly 31 skips February");
        check(fresh.DueAt(last.AddMinutes(2))==last,"timed note near midnight");
        fresh.Schedule(null,true,Pattern.每周);
        check(fresh.Repeat==Pattern.仅一次&&fresh.When==null,"clearing date cancels repetition");
        var saved=QQOptions.For("example@qq.com","fixture-calendar-token");
        check(saved.AppliesTo(" EXAMPLE@qq.com ")&&!saved.AppliesTo("other@qq.com")&&saved.Read()=="fixture-calendar-token"
            &&!JsonSerializer.Serialize(saved).Contains("fixture-calendar-token"),"calendar code protected, reusable only with matching address");
        var blank=new Config();
        check(!blank.Mail.Enabled&&blank.Mail.Account==""&&blank.Mail.Receiver==""&&blank.Mail.Secret==""&&blank.QQ.Address==""&&blank.QQ.Secret=="","no accounts or mail credentials in a clean profile");
        check(typeof(QQOptions).Assembly.GetManifestResourceNames().All(x=>!x.Contains("SealedDefaults",StringComparison.OrdinalIgnoreCase)),"no private preset resource in this build");
    }
}
