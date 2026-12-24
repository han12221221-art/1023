using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Threading;
using System.Xml;
using System.Xml.Linq;

namespace QingTime;

// Read-only CalDAV discovery. Never forward credentials to another host,
// even if a discovery response contains a redirect or absolute collection URL.
internal sealed record QqSource(Uri Link,string Title,string Hint,bool Selected);
internal sealed class QqCalendar : IDisposable
{
    readonly HttpClient client;
    static readonly Uri Origin=new("https://dav.qq.com/");
    static readonly XNamespace D="DAV:", C="urn:ietf:params:xml:ns:caldav";
    const string Info="""<d:propfind xmlns:d="DAV:" xmlns:c="urn:ietf:params:xml:ns:caldav"><d:prop><d:current-user-principal/><d:resourcetype/><c:calendar-home-set/><d:displayname/><d:owner/><d:current-user-privilege-set/><c:schedule-default-calendar-URL/></d:prop></d:propfind>""";
    const string Query="""<c:calendar-query xmlns:d="DAV:" xmlns:c="urn:ietf:params:xml:ns:caldav"><d:prop><d:getetag/><c:calendar-data/></d:prop><c:filter><c:comp-filter name="VCALENDAR"><c:comp-filter name="VEVENT"/></c:comp-filter></c:filter></c:calendar-query>""";
    const string Listing="""<d:propfind xmlns:d="DAV:"><d:prop><d:getetag/><d:resourcetype/><d:getcontenttype/></d:prop></d:propfind>""";
    internal QqCalendar(string address,string code,HttpMessageHandler? mock=null)
    {
        if(!System.Net.Mail.MailAddress.TryCreate(address,out var account)||account.Address!=address||
           !new[]{"qq.com","foxmail.com","vip.qq.com"}.Contains(account.Host.ToLowerInvariant()))throw new ArgumentException("请填写完整的 QQ 邮箱地址。");
        if(string.IsNullOrWhiteSpace(code))throw new ArgumentException("请输入 QQ 邮箱生成的日历授权码。");
        client=new HttpClient(mock??new HttpClientHandler{AllowAutoRedirect=false,UseCookies=false,AutomaticDecompression=DecompressionMethods.GZip|DecompressionMethods.Deflate})
           {Timeout=TimeSpan.FromSeconds(35),MaxResponseContentBufferSize=48000000};
        client.DefaultRequestHeaders.Authorization=new AuthenticationHeaderValue("Basic",Convert.ToBase64String(Encoding.UTF8.GetBytes(address+":"+code)));
        client.DefaultRequestHeaders.UserAgent.ParseAdd("QingTime/1.2");
    }
    public void Dispose()=>client.Dispose();
    internal static Uri Bound(Uri source,string value)
    {
        var u=new Uri(source,value.Trim());
        if(u.Scheme!="https"||u.IdnHost!="dav.qq.com"||u.Port!=443||u.UserInfo!="")throw new InvalidDataException("QQ 日历返回了其他服务器的地址，已停止连接。");
        return u;
    }
    static bool InCollection(Uri collection,Uri item)
    {
        var root=collection.AbsolutePath.TrimEnd('/');
        return item.AbsolutePath==root||item.AbsolutePath.StartsWith(root+"/",StringComparison.Ordinal);
    }
    async Task<string> Send(Uri uri,string command,string? xml,CancellationToken token,int depth=0,Uri? collection=null)
    {
        if(command is not ("PROPFIND" or "REPORT" or "GET"))throw new InvalidOperationException();
        for(int i=0;i<4;i++) {
            using var request=new HttpRequestMessage(new HttpMethod(command),Bound(Origin,uri.AbsoluteUri));
            if(xml!=null){
                request.Headers.Add("Depth",depth.ToString());
                request.Content=new StringContent(xml,Encoding.UTF8,"application/xml");
            }
            using var res=await client.SendAsync(request,token);
            if((int)res.StatusCode is >=300 and <400 && res.Headers.Location is {} target){
                uri=Bound(uri,target.ToString());
                if(collection!=null&&!InCollection(collection,uri))throw new InvalidDataException("日历返回的地址不属于所选日历，已停止读取。");
                continue;
            }
            if(res.StatusCode==HttpStatusCode.Unauthorized)throw new InvalidDataException("验证失败。请确认邮箱账号、CalDAV 服务和授权码。");
            res.EnsureSuccessStatusCode();
            return await res.Content.ReadAsStringAsync(token);
        }
        throw new InvalidDataException("日历服务重定向次数过多。");
    }
    static XDocument ReadXml(string data){
        using var source=new StringReader(data);
        using var reader=XmlReader.Create(source,new XmlReaderSettings{DtdProcessing=DtdProcessing.Prohibit,XmlResolver=null,MaxCharactersInDocument=48000000});
        return XDocument.Load(reader,LoadOptions.PreserveWhitespace);
    }
    async Task<XDocument> Find(Uri u,CancellationToken token,bool list=false)=>ReadXml(await Send(u,"PROPFIND",Info,token,list?1:0));
    static string? Href(XDocument x,XName parent)=>x.Descendants(parent).Elements(D+"href").Select(n=>n.Value.Trim()).FirstOrDefault(s=>s!="");
    static bool CanFallback(HttpRequestException ex)=>ex.StatusCode is HttpStatusCode.Forbidden or HttpStatusCode.NotFound or HttpStatusCode.MethodNotAllowed or HttpStatusCode.NotImplemented or HttpStatusCode.BadRequest;
    readonly HashSet<Uri> discovered=new();
    internal static QqSource Describe(Uri url,string label,bool primary=false,bool external=false,bool readOnly=false)
    {
        var path=Uri.UnescapeDataString(url.AbsolutePath).ToLowerInvariant().TrimEnd('/');
        string name=label.Trim();
        if(name=="")name=path.Split('/').LastOrDefault()?.Trim()??"";
        if(name=="")name="未命名日历";
        var norm=string.Concat(name.Where(x=>!char.IsWhiteSpace(x))).ToLowerInvariant();
        var combined=norm+" "+path;
        bool Birthday=combined.Contains("生日")||combined.Contains("birthday");
        bool holiday=combined.Contains("节假")||combined.Contains("節假")||combined.Contains("节日")||combined.Contains("holiday")||combined.Contains("假期")||combined.Contains("农历");
        bool subscribed=external||new[]{"订阅","訂閱","subscribe","shared","共享","分享","他人","好友","纪念日提醒"}.Any(x=>combined.Contains(x));
        bool recognized=norm is "我的日历" or "我的日程" or "我的行事曆" or "我的日曆" or "默认日历" or "主日历" or "个人日历" or "mycalendar" or "personal" or "default" or "默认日程" or "我的日历（自己创建的日程）";
        bool personal=(!Birthday&&!holiday&&!subscribed&&!readOnly)&&(primary||recognized);
        string hint=Birthday?"生日日历":holiday?"节假日日历":subscribed?"订阅或共享日历":readOnly?"只读日历":personal?"个人日历":"其他日历";
        return new(url,name,hint,personal);
    }
    public async Task<List<QqSource>> Locations(CancellationToken token){
        Uri baseUri=Origin;XDocument user;
        try{user=await Find(Origin,token);}
        catch(HttpRequestException ex) when(CanFallback(ex)) {
            baseUri=Bound(Origin,"/.well-known/caldav");
            user=await Find(baseUri,token);
        }
        discovered.Clear();
        var defaultPath=Href(user,C+"schedule-default-calendar-URL");
        var home=Href(user,C+"calendar-home-set");
        var principal=Href(user,D+"current-user-principal");
        if(home==null&&principal!=null){
            baseUri=Bound(baseUri,principal);
            var principalInfo=await Find(baseUri,token);
            home=Href(principalInfo,C+"calendar-home-set");
            defaultPath??=Href(principalInfo,C+"schedule-default-calendar-URL");
        }
        var location=home==null?baseUri:Bound(baseUri,home);
        var x=await Find(location,token,true);
        defaultPath??=Href(x,C+"schedule-default-calendar-URL");
        var list=new List<QqSource>();
        Uri? mainCalendar=null;
        foreach(var v in x.Descendants(D+"response")){
            var rt=v.Descendants(D+"resourcetype").Elements().ToArray();
            if(!rt.Any(t=>t.Name==C+"calendar"||t.Name.LocalName=="subscribed"))continue;
            var href=v.Element(D+"href")?.Value;
            if(string.IsNullOrWhiteSpace(href))continue;
            Uri link;
            try{link=Bound(location,href);}catch(InvalidDataException){continue;}
            if(!discovered.Add(link))continue;
            string name=v.Descendants(D+"displayname").Select(e=>e.Value).FirstOrDefault(s=>!string.IsNullOrWhiteSpace(s))??"";
            var privileges=v.Descendants(D+"current-user-privilege-set").Descendants(D+"privilege").Elements().Select(n=>n.Name.LocalName).ToHashSet();
            bool readOnly=privileges.Contains("read")&&!privileges.Overlaps(new[]{"all","bind","write","write-content"});
            bool external=rt.Any(t=>t.Name.LocalName is "subscribed" or "shared" or "shared-owner");
            var owner=v.Descendants(D+"owner").Elements(D+"href").FirstOrDefault()?.Value;
            if(!string.IsNullOrWhiteSpace(owner)&&!string.IsNullOrWhiteSpace(principal)
              && Uri.TryCreate(location,owner,out var o)&&Uri.TryCreate(location,principal,out var person))
                external|=!o.AbsolutePath.TrimEnd('/').Equals(person.AbsolutePath.TrimEnd('/'),StringComparison.OrdinalIgnoreCase);
            bool main=defaultPath!=null&&Uri.TryCreate(location,defaultPath,out var current)&&current.AbsolutePath.TrimEnd('/')==link.AbsolutePath.TrimEnd('/');
            var source=Describe(link,name,main,external,readOnly);
            if(main&&source.Selected)mainCalendar=link;
            list.Add(source);
        }
        if(list.Count(x=>x.Selected)>1)
            list=list.Select(x=>x with{Selected=x.Link==mainCalendar}).ToList();
        list=list.OrderByDescending(x=>x.Selected).ToList();
        if(list.Count==0)throw new InvalidDataException("没有发现可读取的日历。请检查 QQ 邮箱的 CalDAV 服务，或导入 .ics 文件。");
        return list;
    }
    public async Task<List<string>> Read(IEnumerable<QqSource> selected,CancellationToken token,IProgress<string>? progress=null)
    {
        var calendars=selected.Select(x=>x.Link).Distinct().ToList();
        if(calendars.Count==0||calendars.Any(x=>!discovered.Contains(x)))throw new InvalidDataException("请在本次读取的日历中至少选择一个。");
        var raw=new List<string>();
        long total=0;int index=0;
        void Add(string s){
            if(!s.Contains("BEGIN:VCALENDAR",StringComparison.OrdinalIgnoreCase))return;
            if((total+=s.Length)>48000000||raw.Count>=25000)throw new InvalidDataException("日历数据量较大，请按文件分批导入。");
            raw.Add(s);
        }
        foreach(var url in calendars){
            progress?.Report($"正在读取第 {++index} / {calendars.Count} 个日历");
            XDocument x;
            try{x=ReadXml(await Send(url,"REPORT",Query,token,1,url));}
            catch(HttpRequestException ex) when(CanFallback(ex)){x=ReadXml(await Send(url,"PROPFIND",Listing,token,1,url));}
            var pending=new List<Uri>();
            foreach(var item in x.Descendants(D+"response")){
                if(item.Element(D+"href") is {} path&&!InCollection(url,Bound(url,path.Value)))continue;
                var txt=item.Descendants(C+"calendar-data").FirstOrDefault()?.Value;
                if(!string.IsNullOrWhiteSpace(txt)){Add(txt);continue;}
                if(item.Descendants(D+"collection").Any()||item.Element(D+"href") is not {} href)continue;
                var entry=Bound(url,href.Value);
                if(entry!=url&&!entry.AbsolutePath.EndsWith('/'))pending.Add(entry);
            }
            foreach(var set in pending.Distinct().Chunk(80)){
                token.ThrowIfCancellationRequested();
                progress?.Report($"已读取 {raw.Count} 条日历记录…");
                string xml=new XElement(C+"calendar-multiget",new XAttribute(XNamespace.Xmlns+"c",C),new XAttribute(XNamespace.Xmlns+"d",D),
                    new XElement(D+"prop",new XElement(C+"calendar-data")),set.Select(u=>new XElement(D+"href",u.PathAndQuery))).ToString();
                var returned=new HashSet<Uri>();
                try {
                    var batch=ReadXml(await Send(url,"REPORT",xml,token,1,url));
                    foreach(var item in batch.Descendants(D+"response")){
                        var data=item.Descendants(C+"calendar-data").FirstOrDefault()?.Value;
                        if(string.IsNullOrWhiteSpace(data)||item.Element(D+"href") is not {} h)continue;
                        var entry=Bound(url,h.Value);
                        if(set.Contains(entry)){returned.Add(entry);Add(data);}
                    }
                }catch(HttpRequestException ex) when(CanFallback(ex)){}
                foreach(var u in set.Where(u=>!returned.Contains(u)))Add(await Send(u,"GET",null,token,0,url));
            }
        }
        return raw;
    }
}
