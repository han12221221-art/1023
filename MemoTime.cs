namespace QingTime;

internal sealed record MemoSlot(Memo Note,DateTime? At,bool Done)
{
    public string Caption(){
        if(At is not {} when)return "未设日期";
        string label=(when.Date-DateTime.Today).Days switch{
            0=>"今天",1=>"明天",-1=>"昨天",_=>when.ToString(when.Year==DateTime.Today.Year?"M月d日":"yyyy.M.d")
        };
        return label+"  "+(Note.AllDay?"全天":Fmt.Clock(when))+(Note.Repeat==Pattern.仅一次?"":"  ·  "+Note.RepeatLabel);
    }
}

public sealed partial class Memo
{
    public DateTime? When{get;set;}
    public bool AllDay{get;set;}=true;
    public Pattern Repeat{get;set;}=Pattern.仅一次;
    // Monday is bit 0. Older weekly notes have no mask and use the original date.
    public int Weekdays{get;set;}
    internal static int WeekBit(DateTime d)=>1<<(((int)d.DayOfWeek+6)%7);
    internal int DaysMask=>Weekdays!=0?Weekdays:When is {} d?WeekBit(d):0;
    internal static string WeekLabel(int mask)=>"每周"+string.Join("、",
        Enumerable.Range(0,7).Where(i=>(mask&(1<<i))!=0).Select(i=>"一二三四五六日"[i]));
    internal string RepeatLabel=>Repeat==Pattern.每周?WeekLabel(DaysMask):Repeat.ToString();
    public HashSet<DateTime> CompletedDays{get;set;}=new();
    public DateTime? LastShown{get;set;}

    public Memo Copy(){
        var n=(Memo)MemberwiseClone();n.CompletedDays=new(CompletedDays);return n;
    }
    internal void Schedule(DateTime? at,bool allDay,Pattern repeat,int? weekdays=null)
    {
        if(at==null){allDay=true;repeat=Pattern.仅一次;}
        if(allDay)at=at?.Date;
        int mask=repeat==Pattern.每周?weekdays??WeekBit(at!.Value):0;
        if(repeat==Pattern.每周&&mask is <1 or >127)throw new ArgumentException("请至少选择一个星期。");
        bool same=at==When&&AllDay==allDay&&Repeat==repeat;
        if(same&&repeat==Pattern.每周){
            Weekdays=mask;
            return; // Keep the completion history for previously selected days.
        }
        if(same)return;
        bool wasSeries=Repeat!=Pattern.仅一次;
        if(wasSeries||repeat!=Pattern.仅一次||When.HasValue)Done=false;
        CompletedDays.Clear();LastShown=null;
        When=at;AllDay=allDay;Repeat=repeat;Weekdays=mask;
    }
    internal bool Occurs(DateTime d)
    {
        if(When is not {} start||d.Date<start.Date)return false;
        return Repeat switch{
            Pattern.每天=>true, Pattern.每周=>(DaysMask&WeekBit(d))!=0,
            Pattern.每月=>start.Day==d.Day,_=>start.Date==d.Date
        };
    }
    internal bool IsDone(DateTime d)=>Repeat==Pattern.仅一次?Done:CompletedDays.Contains(d.Date);
    internal void SetDone(DateTime? at,bool done)
    {
        if(Repeat==Pattern.仅一次||at==null)Done=done;
        else if(done)CompletedDays.Add(at.Value.Date);
        else CompletedDays.Remove(at.Value.Date);
        Updated=DateTime.Now;
    }
    internal MemoSlot? ForRange(int range,DateTime now,bool showDone)
    {
        if(When is not {} start)return range==0?new(this,null,Done):null;
        var today=now.Date;
        var first=range switch{
            2=>today.AddDays(-(((int)today.DayOfWeek+6)%7)),3=>today.AddDays(1-today.Day),_=>today
        };
        var end=range switch{2=>first.AddDays(7),3=>first.AddMonths(1),_=>first.AddDays(1)};
        if(Repeat==Pattern.仅一次)
            return range==0||start>=first&&start<end?new(this,start,Done):null;

        // Each series occupies one row. Prefer today or the next available date.
        MemoSlot? completed=null;
        var begin=today<start.Date?start.Date:today;
        if(range==0)end=begin.AddDays(64);
        MemoSlot? Slot(DateTime d)
        {
            if(!Occurs(d))return null;
            var slot=new MemoSlot(this,d.Add(start.TimeOfDay),IsDone(d));
            if(!slot.Done||showDone)return slot;
            completed??=slot;return null;
        }
        for(var d=begin;d<end;d=d.AddDays(1))
            if(Slot(d) is {} result)return result;
        if(range is 2 or 3 && completed==null)
            for(var d=today.AddDays(-1);d>=first&&d>=start.Date;d=d.AddDays(-1))
                if(Slot(d) is {} result)return result;
        return completed;
    }
    internal DateTime? DueAt(DateTime now)
    {
        if(AllDay||When is not {} start)return null;
        var at=now.Date.Add(start.TimeOfDay);
        if(at>now)at=at.AddDays(-1);
        if(now-at>TimeSpan.FromMinutes(5)||at==LastShown||!Occurs(at)||IsDone(at))return null;
        return at;
    }
}
public sealed partial class Shell
{
    void CheckMemos(DateTime now)
    {
        if(simulated)return;
        foreach(var note in db.Notes.ToArray()){
            if(note.DueAt(now) is not {} at)continue;
            note.LastShown=at;
            Save();Chime();MemoAlert(note,at).Show();
        }
    }
    internal Window MemoAlert(Memo note,DateTime at)
    {
        var dlg=new Sheet("备忘提醒","memo",428,true);
        var summary=Wrap(note.Title,19,Ink);summary.FontWeight=FontWeights.Bold;
        summary.Into(dlg.Form);
        H(Ico("clock",16),T(at.ToString("M月d日  ")+Fmt.Clock(at)+"  ·  "+note.RepeatLabel,13,Blue).M(7)).M(0,12).Into(dlg.Form);
        if(note.Content.Length>0){
            var sc=Scroll(Wrap(note.Content,14,Ink));sc.MaxHeight=160;
            Box(sc,Light,10,13).M(0,16).Into(dlg.Form);
        }
        var foot=Cols(0,-1,-1);
        Btn("知道了",dlg.Close,"muted","",88,40).M(0,0,9).Into(foot,1);
        Btn(note.Repeat==Pattern.仅一次?"标为完成":"完成本次",()=>{
            if(db.Notes.Contains(note)&&note.Occurs(at)){
                note.SetDone(at,true);Save();
                if(page==6)Navigate(6);
            }
            dlg.Close();
        },"main","check",126,40).Into(foot,2);
        foot.M(0,21).Into(dlg.Form);
        return dlg;
    }
}
