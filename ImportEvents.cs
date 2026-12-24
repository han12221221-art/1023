using Ical.Net;
using Ical.Net.DataTypes;
using Ical.Net.CalendarComponents;
using Ical.Net.Evaluation;
using System.Threading;
using System.Text;
using System.Text.RegularExpressions;
using VCalendar = Ical.Net.Calendar;
namespace QingTime;

internal sealed class ImportBatch
{
    public readonly List<Plan> Items=new();
    public int Skipped, Repeat, Bounded;
    public string? Issue;
    public void Warn(string reason){Skipped++;Issue??=reason;}
}

internal static class CalendarReader
{
    static string Label(string? s,int limit)
    {
        var text=(s??"").Trim();
        return text.Length<=limit ? text : text[..limit];
    }
    static DateTime Local(CalDateTime d)
    {
        if(!d.HasTime)return d.Value.Date.AddHours(9);
        if(d.IsFloating)return DateTime.SpecifyKind(d.Value,DateTimeKind.Unspecified);
        return DateTime.SpecifyKind(d.AsUtc.ToLocalTime(),DateTimeKind.Unspecified);
    }
    static bool IsCancelled(CalendarEvent e)=>string.Equals(e.Status,"CANCELLED",StringComparison.OrdinalIgnoreCase);
    static string Identity(Plan p)=>p.Name.Trim()+"|"+p.Start.ToString("O")+"|"+p.Repeat+"|"+p.Days;
    static bool UseNative(Plan p,CalendarEvent ev)
    {
        if(ev.ExceptionDates.GetAllDates().Any()||ev.Properties.Any(x=>x.Name=="EXRULE")||ev.RecurrenceDates.GetAllDates().Any()||
            ev.RecurrenceDates.GetAllPeriods().Any())return false;
        if(ev.RecurrenceRule is not {} r)return true;
        if(r.Count.HasValue||r.Until!=null||r.Interval>1||r.ByHour.Any()||r.ByMinute.Any()||
            r.BySecond.Any()||r.BySetPosition.Any()||r.ByYearDay.Any()||r.ByWeekNo.Any())return false;
        string type=r.Frequency.ToString().ToUpperInvariant();
        if(r.ByDay.Any()&&type!="WEEKLY")return false;
        if(r.ByMonthDay.Any()&&(type is not ("MONTHLY" or "YEARLY")||r.ByMonthDay.Count!=1||r.ByMonthDay[0]!=p.Start.Day))return false;
        if(r.ByMonth.Any()&&(type!="YEARLY"||r.ByMonth.Count!=1||r.ByMonth[0]!=p.Start.Month))return false;
        if(ev.DtStart?.TzId is string tz && tz!="Asia/Shanghai"&&tz!="China Standard Time"&&tz!="UTC"&&tz!="Asia/Hong_Kong")return false;
        switch(type){
            case "DAILY":p.Repeat=Pattern.每天;return true;
            case "WEEKLY":
                if(r.ByDay.Any(d=>d.Offset.HasValue))return false;
                p.Repeat=Pattern.每周;p.Days=0;
                foreach(var d in r.ByDay)p.Days|=1<<(((int)d.DayOfWeek+6)%7);
                if(p.Days==0)p.Days=1<<(((int)p.Start.DayOfWeek+6)%7);
                return true;
            case "MONTHLY":p.Repeat=Pattern.每月;return true;
            case "YEARLY":p.Repeat=Pattern.每年;return true;
            default:return false;
        }
    }
    static List<DateTime> Expand(List<CalendarEvent> group,DateTime now,CancellationToken token,out bool bounded)
    {
        var dates=new SortedSet<DateTime>(); bounded=false;
        var skip=new HashSet<DateTime>(group.Where(x=>x.RecurrenceIdentifier!=null).Select(x=>Local(x.RecurrenceIdentifier!.StartTime)));
        DateTime limit=now.Date.AddYears(10);
        foreach(var e in group)
        {
            if(IsCancelled(e)||e.DtStart==null) continue;
            if(e.RecurrenceIdentifier!=null){dates.Add(Local(e.DtStart));continue;}
            if(e.RecurrenceRule?.Frequency.ToString().ToUpperInvariant() is "SECONDLY" or "MINUTELY" or "HOURLY")
                throw new InvalidDataException("不导入每小时或更高频率的重复规则。");
            var options=new EvaluationOptions{MaxUnmatchedIncrementsLimit=2000};
            int n=0;var start=Local(e.DtStart);
            if(start>limit)limit=start.AddYears(10);
            foreach(var rec in e.GetOccurrences(new CalDateTime(start.Date),options)) {
                token.ThrowIfCancellationRequested();
                DateTime d=Local(rec.Period.StartTime);
                if(d>limit||++n>25000){bounded=true;break;}
                if(!skip.Contains(d))dates.Add(d);
            }
        }
        return dates.ToList();
    }
    public static ImportBatch Parse(IEnumerable<string> files,IEnumerable<Plan> known,DateTime now,CancellationToken token=default)
    {
        var result=new ImportBatch();
        var keys=new HashSet<string>(known.Where(x=>x.Reminder&&x.ImportKey!="").Select(x=>x.ImportKey),StringComparer.Ordinal);
        var signatures=new HashSet<string>(known.Where(x=>x.Reminder).Select(Identity));
        int occurrences=0;
        foreach(var data in files)
        {
            token.ThrowIfCancellationRequested();
            if(!data.Contains("BEGIN:VEVENT",StringComparison.OrdinalIgnoreCase)){result.Warn("没有找到日历事件。");continue;}
            CalendarCollection? calendars;
            try{
                var raw=Regex.Replace(data.Trim('\uFEFF',' ','\r','\n'),@"(?i)TZID=""?China Standard Time""?","TZID=Asia/Shanghai");
                calendars=CalendarCollection.Load(raw);
            }catch(Exception){result.Warn("部分日历文件格式无法识别。");continue;}
            if(calendars==null)continue;
            foreach(var cal in calendars){
                if(string.Equals(cal.Method,"CANCEL",StringComparison.OrdinalIgnoreCase))continue;
                foreach(var group in cal.Events.GroupBy(x=>x.Uid??Guid.NewGuid().ToString())) {
                    token.ThrowIfCancellationRequested();
                    try{
                        var items=group.ToList();
                        var ev=items.Where(x=>x.RecurrenceIdentifier==null).OrderByDescending(x=>x.Sequence).FirstOrDefault()??items[0];
                        if(IsCancelled(ev)||ev.DtStart==null){result.Skipped++;continue;}
                        var start=Local(ev.DtStart);
                        if(start.Year is <1900 or >2199){result.Warn("部分日期超出日历范围。");continue;}
                        var name=Label(ev.Summary,200);
                        if(name=="")name="未命名日程";
                        string detail=string.Join("\n",new[]{Label(ev.Location,256),Label(ev.Description,2500)}.Where(x=>x!=""));
                        var plan=new Plan{Job=Job.提醒,Name=name,Start=start,ImportKey="ics:"+group.Key,
                          Repeat=Pattern.仅一次,Days=0,AllDay=!ev.DtStart.HasTime,Detail=detail};
                        if(keys.Contains(plan.ImportKey)){result.Repeat++;continue;}
                        if(items.Count>1||!UseNative(plan,ev)){
                            plan.Instances=Expand(items,now,token,out bool bounded);
                            if(plan.Instances.Count==0){result.Skipped++;continue;}
                            if(bounded)result.Bounded++;
                            plan.Start=plan.Instances[0];
                            occurrences+=plan.Instances.Count;
                        }
                        if(result.Items.Count>=25000||occurrences>300000)throw new InvalidOperationException("日程过多，请分批导入。");
                        if(!signatures.Add(Identity(plan))){result.Repeat++;continue;}
                        keys.Add(plan.ImportKey);
                        plan.Arm(now);if(!plan.Enabled)plan.LastDone=plan.Instances?.LastOrDefault()??plan.Start;
                        result.Items.Add(plan);
                    }catch(OperationCanceledException){throw;}
                    catch(Exception ex){result.Warn(ex is InvalidDataException or InvalidOperationException?ex.Message:"部分日程的时间或重复方式无法识别。");}
                }
            }
        }
        return result;
    }
    public static async Task<List<string>> Files(string[] paths,CancellationToken token)
    {
        var result=new List<string>();long total=0;
        foreach(var path in paths){
            long n=new FileInfo(path).Length;
            if(n>25000000||(total+=n)>60000000)throw new InvalidDataException("单个文件不超过 25 MB，一批不超过 60 MB。");
            var text=await File.ReadAllTextAsync(path,Encoding.UTF8,token);
            if(text.Contains('\uFFFD')){
                Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
                text=await File.ReadAllTextAsync(path,Encoding.GetEncoding(936),token);
            }
            result.Add(text);
        }
        return result;
    }
}
