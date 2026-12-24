using System.Net;
using System.Net.Http;
using System.Threading;
namespace QingTime;
internal static partial class Verify
{
    const string TestCalendar="""
BEGIN:VCALENDAR
VERSION:2.0
PRODID:-//QQ Test//Calendar 1.0//ZH
BEGIN:VEVENT
UID:weekly@example.invalid
DTSTART;TZID=Asia/Shanghai:20261221T150000
RRULE:FREQ=WEEKLY;BYDAY=MO,WE
SUMMARY:项目会议
LOCATION:一号会议室
END:VEVENT
BEGIN:VEVENT
UID:annual@example.invalid
DTSTART;VALUE=DATE:20000210
RRULE:FREQ=YEARLY
SUMMARY:纪念日
END:VEVENT
BEGIN:VEVENT
UID:utc@example.invalid
DTSTART:20261225T073000Z
SUMMARY:跨时区
 日程
END:VEVENT
BEGIN:VEVENT
UID:limited@example.invalid
DTSTART:20261221T100000
RRULE:FREQ=DAILY;COUNT=4
EXDATE:20261222T100000
SUMMARY:排除一天
END:VEVENT
BEGIN:VEVENT
UID:old@example.invalid
DTSTART:20221210T103000
SUMMARY:过往记录
END:VEVENT
BEGIN:VEVENT
UID:cancel@example.invalid
DTSTART:20261225T113000
SUMMARY:已取消的会议
STATUS:CANCELLED
END:VEVENT
END:VCALENDAR
""";
    sealed class MockDav : HttpMessageHandler
    {
        public int Count;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken token)
        {
            if(request.RequestUri?.Host!="dav.qq.com"||request.RequestUri.Scheme!="https"||request.Headers.Authorization?.Scheme!="Basic")throw new Exception("wrong host");
            string verb=request.Method.Method;
            string info=(verb,request.RequestUri.AbsolutePath) switch{
                ("PROPFIND","/")=>"<d:current-user-principal><d:href>/u/23</d:href></d:current-user-principal>",
                ("PROPFIND","/u/23")=>"<c:calendar-home-set><d:href>/h/</d:href></c:calendar-home-set>",
                ("PROPFIND","/h/")=>"<d:resourcetype><c:calendar/><d:collection/></d:resourcetype><d:displayname>我的日历</d:displayname>",
                ("REPORT","/h/events/")=>"<c:calendar-data><![CDATA["+TestCalendar+"]]></c:calendar-data>",
                _=>throw new Exception("unexpected request "+request.Method)
            };
            var xml="<d:multistatus xmlns:d=\"DAV:\" xmlns:c=\"urn:ietf:params:xml:ns:caldav\"><d:response><d:href>/h/events/</d:href><d:propstat><d:prop>"+info+"</d:prop></d:propstat></d:response></d:multistatus>";
            if(request.RequestUri.AbsolutePath=="/h/"){
                string Other(string path,string title,string extra="")=>"<d:response><d:href>/h/"+path+"/</d:href><d:propstat><d:prop><d:displayname>"+title+"</d:displayname><d:resourcetype><c:calendar/>"+extra+"</d:resourcetype></d:prop></d:propstat></d:response>";
                xml=xml.Replace("</d:multistatus>",Other("contacts","QQ 好友生日")+Other("holidays","节假日日历")+Other("sports","赛事","<d:subscribed/>")+Other("team","共享项目")+"</d:multistatus>");
            }
            Count++;return Task.FromResult(new HttpResponseMessage(HttpStatusCode.MultiStatus){Content=new StringContent(xml)});
        }
    }
    static void CalendarTests(Action<bool,string> check)
    {
        var stub=new MockDav();
        using var client=new QqCalendar("fixture@qq.com","not-an-account",stub);
        var calendars=Task.Run(()=>client.Locations(CancellationToken.None)).GetAwaiter().GetResult();
        check(stub.Count==3&&calendars.Count==5,"discovery requests only collection metadata");
        check(calendars.Count(x=>x.Selected)==1&&calendars.Single(x=>x.Selected).Title=="我的日历","only own calendar selected");
        check(calendars.Any(x=>x.Title=="QQ 好友生日"&&!x.Selected)&&calendars.Any(x=>x.Title=="赛事"&&!x.Selected)&&calendars.Any(x=>x.Title=="节假日日历"&&!x.Selected),"leave birthdays, subscriptions, holidays unchecked");
        bool refused=false;
        try{Task.Run(()=>client.Read(Array.Empty<QqSource>(),CancellationToken.None)).GetAwaiter().GetResult();}catch(InvalidDataException){refused=true;}
        check(refused&&stub.Count==3,"empty calendar choice cannot trigger a download");
        refused=false;
        try{Task.Run(()=>client.Read(new[]{calendars[0] with{Link=new Uri("https://dav.qq.com/other/")}},CancellationToken.None)).GetAwaiter().GetResult();}catch(InvalidDataException){refused=true;}
        check(refused&&stub.Count==3,"unknown collection cannot trigger a download");
        var address=new Uri("https://dav.qq.com/h/events/");
        check(!QqCalendar.Describe(address,"好友生日",true).Selected&&!QqCalendar.Describe(address,"我的日历",false,true).Selected
            &&!QqCalendar.Describe(address,"个人日历",false,false,true).Selected,"excluded calendars cannot override safeguards");
        check(!QqCalendar.Describe(address,"自定义名称").Selected&&QqCalendar.Describe(address,"自定义名称",true).Selected,"recognize server primary and leave unknown collections unchecked");
        var files=Task.Run(()=>client.Read(calendars.Where(c=>c.Selected),CancellationToken.None)).GetAwaiter().GetResult();
        check(files.Count==1&&stub.Count==4,"mock QQ CalDAV principal, home, list, query");
        bool denied=false;
        try{QqCalendar.Bound(new Uri("https://dav.qq.com"),"https://example.invalid/cal");}catch(InvalidDataException){denied=true;}
        check(denied,"credential origin restricted");
        var now=new DateTime(2026,12,20,18,0,0);
        var result=CalendarReader.Parse(files,new List<Plan>(),now);
        check(result.Items.Count==5&&result.Skipped==1,"import fixture including cancellation "+result.Items.Count+" "+result.Issue);
        var items=result.Items;
        var first=items.Single(x=>x.Name=="项目会议");
        check(first.Job==Job.提醒&&first.Repeat==Pattern.每周&&first.Days==5&&first.Detail=="一号会议室","Chinese title, weekday, location");
        var annual=items.Single(x=>x.Name=="纪念日");
        check(annual.AllDay&&annual.Repeat==Pattern.每年&&annual.Due==new DateTime(2027,2,10,9,0,0),"all-day yearly date at nine");
        check(items.Any(x=>x.Name=="跨时区日程"&&x.Start==new DateTime(2026,12,25,7,30,0,DateTimeKind.Utc).ToLocalTime()),"folded UTF-8 summary and UTC conversion");
        var series=items.Single(x=>x.Name=="排除一天");
        check(series.Instances?.Count==3&&!series.FallsOn(now.AddDays(2))&&series.FallsOn(now.AddDays(3)),"COUNT and EXDATE");
        check(!items.Single(x=>x.Name=="过往记录").Enabled,"history no alert");
        var again=CalendarReader.Parse(files,items,now);
        check(again.Items.Count==0&&again.Repeat==5,"second import is idempotent");
        check(CalendarReader.Parse(new[]{"not a calendar"},items,now).Items.Count==0,"invalid file ignored");
        var huge=new System.Text.StringBuilder("BEGIN:VCALENDAR\r\nVERSION:2.0\r\nPRODID:-//Test//Import//ZH\r\n");
        for(int i=0;i<1500;i++){
            huge.Append($"BEGIN:VEVENT\r\nUID:many-{i}@example.invalid\r\nSUMMARY:会议 {i}\r\nDTSTART:{now.AddDays(i-700):yyyyMMdd}T090000\r\nEND:VEVENT\r\n");
        }
        huge.Append("END:VCALENDAR\r\n");
        var batch=CalendarReader.Parse(new[]{huge.ToString()},Array.Empty<Plan>(),now);
        check(batch.Items.Count==1500&&batch.Items.Count(x=>x.Enabled)==799,"1500 calendar records including history");
        var savedBatch=JsonSerializer.Deserialize<List<Plan>>(JsonSerializer.Serialize(batch.Items))!;
        check(savedBatch.Count==1500&&savedBatch.All(x=>x.Reminder),"bulk save round trip and power isolation");
        check(CalendarReader.Parse(new[]{huge.ToString()},savedBatch,now).Repeat==1500,"all 1500 duplicate events recognized");
        var notes=new Config();
        notes.Notes.Add(new Memo{Group=3,Title="四象限",Done=true});
        var copy=JsonSerializer.Deserialize<Config>(JsonSerializer.Serialize(notes))!;
        check(copy.Notes[0].Done&&copy.Notes[0].Group==3,"memo completion persists");
    }
}
