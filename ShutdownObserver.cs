using System.Diagnostics;
using System.Diagnostics.Eventing.Reader;
using System.Runtime.InteropServices;
using System.Threading;
using System.Xml.Linq;

namespace QingTime;

// The observer has no windows. A cancelled session end can terminate the WPF UI
// before it can read the veto. Never resume a force request after reboot.
internal sealed class ShutdownObserver : IDisposable
{
    internal sealed record Ticket(Guid Id, DateTime Start, long Tick, uint? Input, bool Retry);
    internal record Evidence(int Requests, bool Shutdown, bool Failed, bool Veto, string[] Apps);
    readonly Process worker;
    readonly Ticket ticket;
    static string PathFor(Guid id,string ext)=>Path.Combine(Disk.Root,"power-"+id.ToString("N")+"."+ext);
    ShutdownObserver(Process p,Ticket t){worker=p;ticket=t;}
    internal static ShutdownObserver? Start(bool retry)
    {
        try{
            var p=Process.Start(new ProcessStartInfo(Environment.ProcessPath!,"--watch-power"){
                CreateNoWindow=true,UseShellExecute=false,RedirectStandardInput=true});
            if(p==null)return null;
            return new(p,new(Guid.NewGuid(),DateTime.UtcNow,Environment.TickCount64,SystemPower.InputTick(),retry));
        }catch{return null;}
    }
    internal void Accept()
    {
        try{
            File.WriteAllText(PathFor(ticket.Id,"pending"),"");
            worker.StandardInput.WriteLine(JsonSerializer.Serialize(ticket));
            worker.StandardInput.Close();
        }catch{try{File.Delete(PathFor(ticket.Id,"pending"));}catch{}}
    }
    public void Dispose(){try{worker.StandardInput.Close();}catch{}worker.Dispose();}
    internal static void Disarm()
    {
        try{ foreach(var name in Directory.EnumerateFiles(Disk.Root,"power-*.pending"))File.Delete(name);}catch{}
    }
    [DllImport("user32.dll")] static extern int GetSystemMetrics(int index);
    internal static bool CanRetry(Ticket t,Evidence e,long elapsed,uint? input,bool shuttingDown,bool armed)
        =>t.Retry&&armed&&t.Input.HasValue&&input==t.Input&&!shuttingDown
          &&elapsed is >=60000 and <=105000&&e.Requests==1&&e.Shutdown&&e.Failed&&e.Veto;
    internal static Evidence Read(Ticket t)
    {
        var apps=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        DateTime? request=null,failed=null;int requests=0;bool shutdown=false;
        void Scan(string channel,string filter,Action<EventRecord,DateTime> read){
            var query=new EventLogQuery(channel,PathType.LogName,
                "*[System[("+filter+") and TimeCreated[@SystemTime >= '"+t.Start.ToString("O",CultureInfo.InvariantCulture)+"' and @SystemTime <= '"+t.Start.AddSeconds(105).ToString("O",CultureInfo.InvariantCulture)+"']]]"){ReverseDirection=false};
            using var reader=new EventLogReader(query);
            while(true){
                using var ev=reader.ReadEvent();
                if(ev==null)break;
                if(ev.TimeCreated is not DateTime time||time.ToUniversalTime()<t.Start)continue;
                read(ev,time);
            }
        }
        Scan("System","EventID=1074 or EventID=1073 or EventID=109",(ev,time)=>{
            if(ev.ProviderName=="Microsoft-Windows-Kernel-Power"&&ev.Id==109){requests++;return;}
            if(!string.Equals(ev.ProviderName,"User32",StringComparison.OrdinalIgnoreCase))return;
            if(ev.Id==1074){
                requests++;request=time;
                var first=ev.Properties.FirstOrDefault()?.Value?.ToString()??"";
                shutdown=first.StartsWith(Path.Combine(Environment.SystemDirectory,"shutdown.exe"),StringComparison.OrdinalIgnoreCase)
                    &&(time.ToUniversalTime()-t.Start).TotalSeconds<=25;
            }else if(ev.Id==1073&&request.HasValue&&time>=request)failed=time;
        });
        if(request.HasValue)Scan("Application","EventID=10001",(ev,time)=>{
            if(ev.ProviderName!="Microsoft-Windows-Winsrv"||time<request||time>failed)return;
            string? app=XElement.Parse(ev.ToXml()).Descendants().FirstOrDefault(x=>x.Name.LocalName=="AppName")?.Value;
            if(!string.IsNullOrWhiteSpace(app))apps.Add(Path.GetFileName(app));
        });
        return new(requests,shutdown,failed.HasValue,apps.Count>0,apps.ToArray());
    }
    static void Audit(Ticket t,string text)
    {
        var path=PathFor(t.Id,"audit");
        File.WriteAllText(path+".tmp",JsonSerializer.Serialize(new LogItem(DateTime.Now,"关机核对",text)));
        File.Move(path+".tmp",path,true);
    }
    internal static int Run()
    {
        Ticket? t=null;
        try{
            var raw=Console.ReadLine();
            if(raw==null||raw.Length>1024)return 2;
            t=JsonSerializer.Deserialize<Ticket>(raw);
            if(t==null||t.Id==Guid.Empty||Math.Abs((DateTime.UtcNow-t.Start).TotalSeconds)>32)return 2;
            string armed=PathFor(t.Id,"pending");
            if(!File.Exists(armed)||t.Start.Kind!=DateTimeKind.Utc)return 2;
            long Elapsed()=>Environment.TickCount64-t.Tick;
            while(Elapsed() is >=0 and <60000){
                if(!File.Exists(armed))return 0;
                Thread.Sleep(250);
            }
            Evidence ev=Read(t);
            while(!ev.Failed&&Elapsed()<95000&&File.Exists(armed)){
                Thread.Sleep(1500);ev=Read(t);
            }
            string why=ev.Failed?"Windows 报告关机失败":"未确认 Windows 关机失败";
            if(ev.Apps.Length>0)why+="，尝试阻止的程序："+string.Join("、",ev.Apps.Take(6));
            bool Allowed()=>CanRetry(t,ev,Elapsed(),SystemPower.InputTick(),GetSystemMetrics(0x2000)!=0,File.Exists(armed))
                &&Math.Abs((DateTime.UtcNow-t.Start).TotalMilliseconds-Elapsed())<4000;
            if(!Allowed()){
                Audit(t,why+"。未执行强制关机。");return 0;
            }
            Audit(t,why+"。将强制重试一次。");
            if(!Allowed()){Audit(t,why+"。检测到操作或状态变化，已取消强制重试。");return 0;}
            File.Delete(armed);
            SystemPower.Submit(Job.关机,true).GetAwaiter().GetResult();
            return 0;
        }catch{
            if(t!=null)try{Audit(t,"关机核对或重试未完成，请检查 Windows 系统日志。");}catch{}
            return 1;
        }finally{if(t!=null)try{File.Delete(PathFor(t.Id,"pending"));}catch{}}
    }
    internal static void CleanExpired(){
        try{
            foreach(string file in Directory.EnumerateFiles(Disk.Root,"power-*.pending"))
                if(File.GetLastWriteTimeUtc(file)<DateTime.UtcNow.AddMinutes(-3))File.Delete(file);
        }catch{}
    }
    internal static bool Collect(Config db,Func<bool> save)
    {
        bool any=false;
        try{
            if(!Directory.Exists(Disk.Root))return false;
            foreach(var file in Directory.EnumerateFiles(Disk.Root,"power-*.audit")){
                var log=JsonSerializer.Deserialize<LogItem>(File.ReadAllText(file));
                if(log==null)continue;
                if(!db.History.Contains(log))db.History.Insert(0,log);
                if(db.History.Count>500)db.History.RemoveRange(500,db.History.Count-500);
                if(save())File.Delete(file);
                any=true;
            }
        }catch{}
        return any;
    }
}
