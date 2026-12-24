namespace QingTime;

public sealed record FocusDay(int Sessions,int Minutes);

public sealed partial class Config
{
    public Dictionary<DateTime,FocusDay> FocusHistory {get;set;}=new();
    public string LocalBackupSecret {get;set;}="";
    internal void ChangeDay(DateTime date){
        if(StatsDay.Date==date.Date)return;
        if(Sessions>0||Minutes>0)FocusHistory[StatsDay.Date]=new(Sessions,Minutes);
        StatsDay=date.Date;FocusHistory.Remove(StatsDay,out var prior);
        Sessions=prior?.Sessions??0;Minutes=prior?.Minutes??0;
    }
    internal Config CopyForImport(){
        var result=(Config)MemberwiseClone();
        result.Plans=new(Plans);result.Notes=new(Notes);
        result.History=new(History);result.FocusHistory=new(FocusHistory);
        return result;
    }
    internal void CommitImport(Config next,Action<Config> persist)
    {
        // Write the whole candidate atomically before updating the live scheduler.
        persist(next);
        Plans=next.Plans;Notes=next.Notes;History=next.History;
        Guard=next.Guard;Chime=next.Chime;TrayClose=next.TrayClose;
        RetryBlockedShutdown=next.RetryBlockedShutdown;CaptureShortcut=next.CaptureShortcut;
        ReminderMinute=next.ReminderMinute;
        WorkMin=next.WorkMin;BreakMin=next.BreakMin;StatsDay=next.StatsDay;
        Sessions=next.Sessions;Minutes=next.Minutes;FocusHistory=next.FocusHistory;
    }
}

// Explicit allowlist. Do not serialize Config, mail, QQ, hardware IDs, logs,
// last dispatch dates, cached passwords or machine-bound API credentials.
internal sealed record BackupPrefs(int WorkMin,int BreakMin,bool Guard,bool Chime,bool TrayClose,
    bool RetryBlockedShutdown,int CaptureShortcut,int ReminderMinute);

internal sealed class BackupData
{
    public required DateTimeOffset Created {get;init;}
    public required BackupPrefs Settings {get;init;}
    public required List<Plan> Plans {get;init;}
    public required List<Memo> Notes {get;init;}
    public required Dictionary<DateTime,FocusDay> Focus {get;init;}

    internal static BackupData Snapshot(Config source,DateTimeOffset now){
        var stats=new Dictionary<DateTime,FocusDay>(source.FocusHistory){
            [source.StatsDay.Date]=new(source.Sessions,source.Minutes)
        };
        return new(){
            Created=now,
            Settings=new(source.WorkMin,source.BreakMin,source.Guard,source.Chime,source.TrayClose,
                source.RetryBlockedShutdown,source.CaptureShortcut,source.ReminderMinute),
            Plans=source.Plans.Select(p=>{var copy=p.Copy();if(p.Instances!=null)copy.Instances=new(p.Instances);return copy;}).ToList(),
            Notes=source.Notes.Select(n=>n.Copy()).ToList(),Focus=stats
        };
    }
    internal void Validate()
    {
        static void Check(bool ok){
            if(!ok)throw new InvalidDataException("数据库中有无效日期、重复编号或不支持的记录，未执行导入。");
        }
        if(Plans==null||Notes==null||Settings==null||Focus==null)throw new InvalidDataException("数据库缺少必要数据。");
        Check(Created!=default&&Settings.WorkMin is >=1 and <=120&&Settings.BreakMin is >=1 and <=120&&
            Settings.CaptureShortcut is >=0 and <=3&&Settings.ReminderMinute is >=0 and <1440);
        Check(Focus.All(x=>x.Key==x.Key.Date&&x.Value is {Minutes:>=0 and <=1000000,Sessions:>=0 and <=1000000}));
        var ids=new HashSet<Guid>();
        foreach(var p in Plans){
            if(p==null)throw new InvalidDataException("存在空计划。");
            Check(p.Id!=Guid.Empty&&ids.Add(p.Id)&&p.Name!=null&&p.Detail!=null&&p.ImportKey!=null&&
                Enum.IsDefined(p.Job)&&Enum.IsDefined(p.Repeat)&&p.Start.Year is >=1900 and <=2199&&
                p.Days is >=0 and <=127&&p.Hold>=0&&p.CycleSeconds>=0&&double.IsFinite(p.CycleSeconds)&&
                (!p.Enabled||p.Due!=default)&&(!p.Lunar||Luna.Valid(p.Start))&&
                (p.Repeat!=Pattern.每周||p.Days!=0||p.Instances!=null));
            if(p.Reminder){
                Check(p.Repeat is not (Pattern.空闲 or Pattern.倒计时));
                if(p.Instances is {} dates){
                    Check(dates.Count>0);
                    for(int i=0;i<dates.Count;i++)Check(dates[i].Year is >=1900 and <=2210&&(i==0||dates[i]>dates[i-1]));
                }
            }else{
                Check(p.Instances==null&&(p.Lead is 180 or 300 or 900)&&
                    (p.Repeat!=Pattern.空闲||p.IdleLock&&p.IdleMinutes>0)&&
                    (p.Repeat!=Pattern.倒计时||p.Duration is >=1 and <=359999));
                if(p.Enabled)Check((p.Job is Job.关机 or Job.重启 or Job.锁屏)&&p.Repeat is not (Pattern.每月 or Pattern.每年));
            }
        }
        ids.Clear();
        foreach(var n in Notes){
            if(n==null)throw new InvalidDataException("存在空备忘。");
            Check(n.Id!=Guid.Empty&&ids.Add(n.Id)&&n.Group is >=0 and <=3&&n.Title!=null&&n.Content!=null&&
                n.CompletedDays!=null&&n.Weekdays is >=0 and <=127&&
                (n.Repeat is Pattern.仅一次 or Pattern.每天 or Pattern.每周 or Pattern.每月)&&
                (n.When is {Year:>=1900 and <=2199}||n.When==null&&n.Repeat==Pattern.仅一次));
        }
    }
    internal Config Prepare(Config live,bool replace,DateTime now)
    {
        Validate();
        var result=live.CopyForImport();
        if(replace){
            result.Plans.Clear();result.Notes.Clear();
            result.Guard=Settings.Guard;result.Chime=Settings.Chime;result.TrayClose=Settings.TrayClose;
            result.CaptureShortcut=Settings.CaptureShortcut;result.RetryBlockedShutdown=Settings.RetryBlockedShutdown;
            result.WorkMin=Settings.WorkMin;result.BreakMin=Settings.BreakMin;
            result.ReminderMinute=Settings.ReminderMinute;
        }
        var ids=result.Plans.Select(x=>x.Id).ToHashSet();
        var keys=result.Plans.Where(x=>x.Reminder&&x.ImportKey!="").Select(x=>x.ImportKey).ToHashSet(StringComparer.Ordinal);
        // A fresh profile creates a disabled example with a different ID on each PC.
        static bool Example(Plan p)=>!p.Enabled&&p.Job==Job.关机&&p.Name=="晚间关机"&&p.Repeat==Pattern.每天&&
            p.Start.TimeOfDay==TimeSpan.FromHours(23.5)&&p.Lead==300&&p.LastDone==null&&p.Ready==default;
        bool hasExample=result.Plans.Any(Example);
        foreach(var item in Plans){
            if(!ids.Add(item.Id))continue;
            if(hasExample&&Example(item))continue;
            if(!replace&&item.Reminder&&item.ImportKey!=""&&!keys.Add(item.ImportKey))continue;
            var p=item.Copy();
            if(p.Instances!=null)p.Instances=new(p.Instances);
            if(p.Repeat==Pattern.工作日){p.Repeat=Pattern.每周;p.Days=31;}
            if(p.Reminder){
                // Don't replay missed alerts when importing an older calendar.
                p.SetDue(p.Enabled?p.Next(now):default,now);
            }else{
                p.ReviewBeforeStart=p.Enabled;
                p.Hold=0;p.Silent=p.Opened=p.Sounded=p.Changed=false;p.AutoDelays=0;
            }
            result.Plans.Add(p);
        }
        var notes=result.Notes.Select(x=>x.Id).ToHashSet();
        foreach(var n in Notes)if(notes.Add(n.Id))result.Notes.Add(n.Copy());
        result.ChangeDay(now.Date);
        if(replace){result.FocusHistory.Clear();result.Minutes=result.Sessions=0;}
        foreach(var (day,entry) in Focus){
            if(day==now.Date){
                result.Sessions=Math.Max(result.Sessions,entry.Sessions);
                result.Minutes=Math.Max(result.Minutes,entry.Minutes);
            }else if(!result.FocusHistory.TryGetValue(day,out var current)||entry.Minutes>current.Minutes)
                result.FocusHistory[day]=entry;
        }
        result.Record("数据恢复",replace?"已覆盖恢复，导入的电源计划已暂停":
            $"合并新增 {result.Plans.Count-live.Plans.Count} 条计划及日程、{result.Notes.Count-live.Notes.Count} 条备忘");
        return result;
    }
}
