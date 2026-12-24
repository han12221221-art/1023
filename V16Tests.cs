using System.Windows.Automation;
using MimeKit;
namespace QingTime;

internal static partial class Verify
{
    static void Version16(string dir,Action<bool,string> check,Action<Window,string> draw,Func<Window,string[]> names)
    {
        static IEnumerable<DependencyObject> Children(DependencyObject parent){
            for(int i=0;i<VisualTreeHelper.GetChildrenCount(parent);i++){
                var node=VisualTreeHelper.GetChild(parent,i);
                yield return node;
                foreach(var child in Children(node))yield return child;
            }
        }
        static T Control<T>(Window w,string label) where T:FrameworkElement=>
            Children((FrameworkElement)w.Content).OfType<T>().Single(x=>AutomationProperties.GetName(x)==label);
        static void Click(Window w,string label){
            Control<Button>(w,label).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            ((FrameworkElement)w.Content).UpdateLayout();
        }
        var now=new DateTime(2026,12,21,10,15,30); // Monday
        static bool Close(double a,double b)=>Math.Abs(a-b)<1e-8;
        var clock=DialState.Clock(now.AddMilliseconds(500),.35);
        check(Close(clock.Hour,(10*3600+15*60+30.5)/43200)&&Close(clock.Minute,930.5/3600)&&Close(clock.Second,30.5/60),
            "hour and minute hands include fractional seconds");
        var cycle=DialState.Countdown(750,1500);
        var later=DialState.Countdown(749.5,1500);
        check(cycle.Remaining==.5&&cycle.Second==.5&&later.Second<cycle.Second&&later.Minute<cycle.Minute,"two countdown hands move counterclockwise and 12:30 is half");
        var tomato=new Pomodoro();tomato.Begin(false,25,now);
        tomato.Toggle(now.AddMilliseconds(1317));double saved=tomato.Seconds(now.AddHours(3));
        check(Close(saved,1498.683)&&tomato.Left(now.AddHours(3))==1499,"paused timer hands do not move");
        tomato.Toggle(now.AddHours(3));
        check(Close(tomato.Seconds(now.AddHours(3)),saved)&&tomato.Left(now.AddHours(4))==0,"subsecond resume and clamp");
        var power=new Plan{Repeat=Pattern.倒计时,Duration=1500};
        check(power.FractionLeft(now)==0,"no decoration on disabled plans");
        power.Arm(now);
        var cfg=new Config{Plans=new(){power},StatsDay=now.Date,Minutes=50,Sessions=2};
        var engine=new Engine(cfg,()=>true);
        check(power.FractionLeft(now)==1&&power.FractionLeft(now.AddSeconds(750))==.5&&power.FractionLeft(power.Due)==0,"remaining arc shrinks to zero");
        engine.Pause(power,now.AddSeconds(750));engine.Pause(power,now.AddHours(1));
        check(power.FractionLeft(now.AddHours(1))==.5,"resume retains power progress");
        power.SetDue(now.AddMinutes(20),now,true);
        check(power.FractionLeft(now.AddMinutes(5))==.75,"postponement uses new time window");

        var legacy=JsonSerializer.Deserialize<Config>("{}")!;
        check(legacy.ReminderMinute==1380,"older profile defaults to 11 PM");
        check(Shell.TryReminderMinute("12","00",false,out var midnight)&&midnight==0&&
            Shell.TryReminderMinute("12","07",true,out int noon)&&noon==727&&
            Shell.TryReminderMinute("11","59",true,out var end)&&end==1439,"midnight noon and last minute convert");
        check(!Shell.TryReminderMinute("00","12",false,out _)&&!Shell.TryReminderMinute("13","01",true,out _)&&
            !Shell.TryReminderMinute("11","60",false,out _)&&!Shell.TryReminderMinute("","30",false,out _),"invalid reminder time rejected");
        cfg.Mail.Enabled=true;cfg.ReminderMinute=615;
        check(!cfg.ReserveNight(now.AddSeconds(-31))&&cfg.ReserveNight(now)&&!cfg.ReserveNight(now.AddSeconds(10)),"custom mail trigger within selected minute only");
        cfg.ReminderMinute=616;
        check(!cfg.ReserveNight(now.AddMinutes(1))&&cfg.ReserveNight(now.AddDays(1).AddMinutes(1)),"same-day change cannot resend");
        cfg.ReminderMinute=midnight;
        check(cfg.ReserveNight(now.Date.AddDays(2))&&!cfg.ReserveNight(now.Date.AddDays(2).AddMinutes(1)),"new day midnight is eligible");
        var original=new Memo{Title="周会",When=now,AllDay=false,Repeat=Pattern.每周};
        check(original.Occurs(now)&&!original.Occurs(now.AddDays(1))&&original.Occurs(now.AddDays(7)),"legacy weekly memo defaults to original weekday");
        original.Schedule(now,false,Pattern.每周,21);
        check(original.Occurs(now)&&!original.Occurs(now.AddDays(1))&&original.Occurs(now.AddDays(2))&&
            original.Occurs(now.AddDays(4))&&!original.Occurs(now.AddDays(-7)),"Mon Wed Fri only, starting on the selected date");
        original.SetDone(now,true);
        check(original.ForRange(2,now,false)?.At==now.AddDays(2)&&original.DueAt(now)==null&&
            original.DueAt(now.AddDays(2))==now.AddDays(2),"complete only one selected weekday");
        var sunday=original.Copy();sunday.Schedule(now,true,Pattern.每周,64);
        check(sunday.Occurs(now.AddDays(6))&&sunday.DueAt(now.AddDays(6))==null&&sunday.ForRange(3,now,false)?.At==now.Date.AddDays(6),"Sunday and all-day memo");
        bool invalid=false;
        try{sunday.Schedule(now,true,Pattern.每周,0);}catch(ArgumentException){invalid=true;}
        check(invalid,"weekly memo cannot save an empty selection");
        cfg.Notes.Add(original);
        var alarm=new Plan{Name="备份例会",Start=now.AddDays(-7),Days=21,Job=Job.提醒,Repeat=Pattern.每周};
        alarm.Arm(now.AddDays(-1));cfg.Plans.Add(alarm);
        var imported=new Plan{Name="日历",Start=now,ImportKey="ics:test-meeting",Instances=new(){now,now.AddDays(7)},Job=Job.提醒,Repeat=Pattern.仅一次};
        imported.Arm(now.AddDays(-1));cfg.Plans.Add(imported);
        var idle=new Plan{Name="自动锁屏",Job=Job.锁屏,Repeat=Pattern.空闲};idle.Arm(now);cfg.Plans.Add(idle);
        cfg.Mail=new MailOptions{Host="smtp.example.invalid",Account="test@example.invalid",Receiver="mail@example.invalid",Secret="smtp-fixture"};
        cfg.QQ=new(){Address="calendar@example.invalid",Secret="calendar-fixture"};
        cfg.LocalBackupSecret="saved-fixture";cfg.DeepSeekSecret="ai-fixture";cfg.MonitorToken="screen-fixture";
        cfg.Record("local-log","history-fixture");cfg.ReminderMinute=945;cfg.WorkMin=40;cfg.CaptureShortcut=1;
        var data=BackupData.Snapshot(cfg,new DateTimeOffset(now));
        string json=JsonSerializer.Serialize(data);
        check(!new[]{"-fixture","example.invalid","LocalBackupSecret","DeepSeek","LastPower","LastNightMail","MonitorToken","History","QQ","Secret"}.Any(json.Contains),
            "backup allowlist excludes credentials, logs, hardware and dispatch stamps");
        var phrase=Guid.NewGuid().ToString("N");
        check(BackupFile.Recall(BackupFile.Remember(phrase))==phrase,"local password cache roundtrip");
        var encrypted=BackupFile.Seal(data,phrase);
        check(!encrypted.SequenceEqual(BackupFile.Seal(data,phrase))&&!System.Text.Encoding.UTF8.GetString(encrypted).Contains(imported.ImportKey),
            "fresh salt and nonce per attachment");
        bool Reject(byte[] bytes,string pass){
            try{BackupFile.Open(bytes,pass);return false;}catch(InvalidDataException){return true;}
        }
        var damaged=encrypted.ToArray();damaged[^1]^=1;
        check(Reject(damaged,phrase)&&Reject(encrypted,phrase+"x")&&Reject(encrypted[..30],phrase),"modified, truncated and incorrect-password backups rejected");
        var msg=cfg.Mail.Message("私人定制数据库备份","测试附件",encrypted);
        using var stream=new MemoryStream();msg.WriteTo(stream);stream.Position=0;
        var mime=MimeMessage.Load(stream);
        var attachment=(MimePart)mime.Attachments.Single();
        using var contents=new MemoryStream();attachment.Content!.DecodeTo(contents);
        check(attachment.FileName=="私人定制数据库.srdz"&&encrypted.SequenceEqual(contents.ToArray())&&mime.To.Mailboxes.Single().Address==cfg.Mail.Receiver,
            "MIME roundtrip preserves Chinese attachment name, recipient and encrypted bytes");
        check(!cfg.Mail.Message("测试","test").Attachments.Any(),"regular reminders have no attachment");
        var read=BackupFile.Open(contents.ToArray(),phrase);
        check(read.Notes.Single().IsDone(now)&&read.Notes.Single().DaysMask==21&&read.Focus[now.Date].Sessions==2&&read.Plans.Count==4,"portable data decodes with recurrence and completion");
        var live=new Config{StatsDay=now.Date,ReminderMinute=60,DeepSeekSecret="local-only",LastNightMail=now.Date};
        check(BackupData.Snapshot(new Config(),DateTimeOffset.Now).Prepare(live,false,now).Plans.Count==1,
            "no duplicate factory example when merging after a reinstall");
        var copy=imported.Copy();copy.Id=Guid.NewGuid();live.Plans.Add(copy);
        var old=original.Copy();old.Title="本机修改";live.Notes.Add(old);
        var merge=read.Prepare(live,false,now);
        check(merge.Plans.Count==5&&merge.Notes.Single().Title=="本机修改"&&merge.ReminderMinute==60&&
            merge.Plans.Count(p=>p.ImportKey==imported.ImportKey)==1,"merge keeps local changes, settings and deduplicates external calendar ID");
        var again=read.Prepare(merge,false,now);
        check(again.Plans.Count==merge.Plans.Count&&again.Notes.Count==1&&again.Minutes==50,"repeated import is idempotent");
        var replace=read.Prepare(live,true,now);
        check(replace.ReminderMinute==945&&replace.WorkMin==40&&replace.CaptureShortcut==1&&replace.DeepSeekSecret=="local-only"&&
            replace.LastNightMail==live.LastNightMail&&replace.Mail==live.Mail&&replace.QQ==live.QQ,"restore keeps local accounts and daily delivery guard");
        check(replace.Plans.Where(p=>!p.Reminder).All(p=>p.Paused)&&replace.Plans.Where(p=>p.Reminder).All(p=>p.Due>now),"imported power jobs suspended, missed appointments not replayed");
        var reloaded=JsonSerializer.Deserialize<Config>(JsonSerializer.Serialize(replace))!;
        int fired=0;var resumed=new Engine(reloaded,()=>true){Notify=(kind,p,_)=>{if(!p.Reminder)fired++;}};
        foreach(var p in reloaded.Plans.Where(p=>!p.Reminder)){
            resumed.Pause(p,now);
            check(p.Paused&&!IdleRule.Update(p,now.AddHours(3),now,false,false,default),"cannot resume imported plan without review "+p.Job);
        }
        resumed.Tick(now.AddHours(2),now);
        check(fired==0&&reloaded.Plans[0].Arm(now)&&!reloaded.Plans[0].Paused,"restart safe, explicit re-arming clears review");
        bool failed=false;
        try{live.CommitImport(replace,_=>throw new IOException());}catch(IOException){failed=true;}
        check(failed&&live.Notes[0].Title=="本机修改"&&live.Plans.Count==2,"failed persistence leaves live data untouched");
        var file=BackupFile.SaveRollback(Path.Combine(dir,"restore-test"),BackupData.Snapshot(live,DateTimeOffset.Now),phrase);
        var rollback=BackupFile.Read(file,phrase);
        check(rollback.Notes[0].Title=="本机修改"&&rollback.Plans.Count==2,"pre-restore backup is readable with the import password");
        live.CommitImport(replace,_=>{});
        check(live.Notes[0].Title=="周会"&&live.Plans.Count==4&&live.Plans[0].Paused,"successful commit updates live scheduler");
        live.ChangeDay(now.AddDays(1));
        check(live.Sessions==0&&live.FocusHistory[now.Date].Minutes==50,"daily totals retained across day change");
        read.Notes[0].Weekdays=128;
        bool refused=false;try{read.Prepare(live,true,now);}catch(InvalidDataException){refused=true;}
        check(refused&&live.Notes[0].DaysMask==21,"invalid input rejected before mutation");
        read.Notes[0].Weekdays=21;

        var sample=new Config{ReminderMinute=985,Notes=new(){original}};
        var win=new Shell(sample,true);
        var editor=win.NoteEditor(original,1);draw(editor,"weekly-memo");
        check("一二三四五六日".All(d=>names(editor).Contains("周"+d)),"all weekday buttons visible");
        Click(editor,"周一");Click(editor,"周三");Click(editor,"周五");Click(editor,"保存备忘");
        check(sample.Notes.Single()==original,"deselecting all weekdays blocks save");
        Click(editor,"周二");Click(editor,"周日");Click(editor,"保存备忘");
        var stored=JsonSerializer.Deserialize<Config>(JsonSerializer.Serialize(sample))!;
        check(stored.Notes.Single().Weekdays==66&&stored.Notes[0].Occurs(now.AddDays(6))&&
            !stored.Notes[0].Occurs(now),"weekly multi-select saves Tue and Sun and survives restart");
        draw(win.BackupPrompt("example@example.invalid",(_,_)=>Task.CompletedTask),"send-backup");
        draw(win.BackupPrompt(null,(_,_)=>Task.CompletedTask,BackupFile.Name),"open-backup");
        draw(win.RestorePreview(read,phrase),"preview-backup");
        win.OpenForTest(5);draw(win,"mail-custom");
        check(new[]{"上午","下午","立即备份","导入数据库","保存设置"}.All(names(win).Contains),"daily time and two manual backup actions");
        Click(win,"上午");
        Control<TextBox>(win,"提醒小时").Text="12";
        Control<TextBox>(win,"提醒分钟").Text="68";
        Click(win,"保存设置");
        check(sample.ReminderMinute==985,"bad minute cannot overwrite existing reminder");
        Control<TextBox>(win,"提醒分钟").Text="05";
        Click(win,"保存设置");
        var opened=JsonSerializer.Deserialize<Config>(JsonSerializer.Serialize(sample))!;
        var restarted=new Shell(opened,true);restarted.OpenForTest(5);draw(restarted,"mail-midnight");
        check(opened.ReminderMinute==5&&Control<TextBox>(restarted,"提醒小时").Text=="12"&&
            Control<TextBox>(restarted,"提醒分钟").Text=="05","save and reload 12:05 AM via WPF controls");
        win.OpenForTest(4);draw(win,"settings");
        var labels=names(win);
        check(labels.Take(7).SequenceEqual(new[]{"小工具","定时关机","备忘录","日程提醒","番茄专注","软件设置","邮箱设置"})&&
            labels.Contains("查看记录")&&!labels.Contains("截图快捷键"),"sidebar order, history entry and removed shortcut row");
        Click(win,"查看记录");draw(win,"history");
        check(win.TestOpenPage()==3,"settings opens history");
        Click(win,"返回软件设置");
        check(win.TestOpenPage()==4,"history returns to settings");
        win.ShowHalfFocusForTest(now);draw(win,"focus-half");
        check(Children((FrameworkElement)win.Content).OfType<TextBlock>().Any(t=>t.Text=="12:30"),"paused focus renders half of a 25 minute session");
        var frozen=new Shell(replace,true);frozen.OpenForTest(0);draw(frozen,"restored-power");
    }
}

public sealed partial class Shell
{
    internal void ShowHalfFocusForTest(DateTime now){
        if(!simulated)throw new InvalidOperationException();
        pom.Begin(false,25,now);pom.Toggle(now.AddSeconds(750));Navigate(2);
    }
}
