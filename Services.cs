using System.Runtime.InteropServices;
using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using MailKit.Security;
using MimeKit;
using Microsoft.Win32;

namespace QingTime;
public static class Disk
{
    public static readonly string Root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"QingTime");
    static readonly JsonSerializerOptions options = new(){WriteIndented=true};
    public static string FileName => Path.Combine(Root,"profile.json");
    public static Config Load()
    {
        if(!File.Exists(FileName)) return new Config();
        var result=JsonSerializer.Deserialize<Config>(File.ReadAllText(FileName)) ?? throw new InvalidDataException();
        if(result.Plans==null || result.Plans.Any(p=>!Enum.IsDefined(p.Job)||!Enum.IsDefined(p.Repeat)||
           p.Repeat==Pattern.空闲&&(!p.IdleLock||p.IdleMinutes<1) || p.Enabled && p.Due==default || !p.Reminder && p.Lead is <10 or >900) ||
           result.Plans.Select(x=>x.Id).Distinct().Count()!=result.Plans.Count)
            throw new InvalidDataException("计划数据不完整");
        if(result.ReminderMinute is <0 or >=1440)result.ReminderMinute=23*60;
        foreach(var p in result.Plans){
            if(p.Repeat==Pattern.工作日){p.Repeat=Pattern.每周;p.Days=31;}
            if(p.Reminder)continue;
            if(p.Job is not (Job.关机 or Job.锁屏 or Job.重启) || p.Repeat is Pattern.每月 or Pattern.每年) {
                p.SetDue(default,DateTime.Now);
                result.Record(p.Name,"旧版动作或周期不再支持，已安全停用");
            }
            if(p.Lead is not (180 or 300 or 900))p.Lead=300;
        }
        return result;
    }
    public static void Save(Config state)
    {
        Directory.CreateDirectory(Root);
        var path=FileName+".tmp";
        File.WriteAllText(path,JsonSerializer.Serialize(state,options),Encoding.UTF8);
        File.Move(path,FileName,true);
    }
    const string RunKey=@"Software\Microsoft\Windows\CurrentVersion\Run";
    public static bool AutoStart()
    {
        using var key=Registry.CurrentUser.OpenSubKey(RunKey);
        return key?.GetValue("QingTime") is string;
    }
    public static void AutoStart(bool on)
    {
        using var key=Registry.CurrentUser.CreateSubKey(RunKey);
        if(on) key.SetValue("QingTime","\""+Environment.ProcessPath+"\" --tray");
        else key.DeleteValue("QingTime",false);
    }
}
public sealed class MailOptions
{
    public bool Enabled {get;set;}
    public string Host {get;set;}="";
    public int Port {get;set;}=465;
    public bool Ssl {get;set;}=true;
    public string Account {get;set;}="";
    public string Receiver {get;set;}="";
    public string Secret {get;set;}="";
    public void SetSecret(string text) => Secret=Convert.ToBase64String(ProtectedData.Protect(Encoding.UTF8.GetBytes(text),null,DataProtectionScope.CurrentUser));
    internal string ReadSecret() => Encoding.UTF8.GetString(ProtectedData.Unprotect(Convert.FromBase64String(Secret),null,DataProtectionScope.CurrentUser));
    public void Check()
    {
        if(Uri.CheckHostName(Host)==UriHostNameType.Unknown||Port<1||Port>65535) throw new ArgumentException("请检查 SMTP 服务器和端口。");
        if(!MailboxAddress.TryParse(Account,out _)||!MailboxAddress.TryParse(Receiver,out _)) throw new ArgumentException("请填写完整的发件邮箱和收件邮箱。");
        if(string.IsNullOrWhiteSpace(Secret)) throw new ArgumentException("请填写邮箱的 SMTP 授权码。");
    }
    internal MimeMessage Message(string title,string text,byte[]? backup=null)
    {
        Check();
        var msg=new MimeMessage();
        msg.From.Add(MailboxAddress.Parse(Account)); msg.To.Add(MailboxAddress.Parse(Receiver));
        msg.Subject=backup==null?"私人定制 · "+title:title;
        var body=new BodyBuilder{TextBody=text+"\r\n\r\n"+Fmt.Stamp(DateTime.Now)};
        if(backup!=null)
            body.Attachments.Add(BackupFile.Name,backup,new ContentType("application","octet-stream"));
        msg.Body=body.ToMessageBody();
        return msg;
    }
    public async Task Send(string title,string text,byte[]? backup=null)
    {
        var msg=Message(title,text,backup);
        using var cancel=new System.Threading.CancellationTokenSource(TimeSpan.FromSeconds(backup==null?25:120));
        using var smtp=new MailKit.Net.Smtp.SmtpClient(){Timeout=15000};
        var ct=cancel.Token;
        await smtp.ConnectAsync(Host,Port,Ssl?SecureSocketOptions.SslOnConnect:SecureSocketOptions.StartTls,ct);
        await smtp.AuthenticateAsync(MailboxAddress.Parse(Account).Address,ReadSecret(),ct);
        await smtp.SendAsync(msg,ct);
        try { await smtp.DisconnectAsync(true,ct); } catch { }
    }
    public static string Reason(Exception ex) => ex switch {
        OperationCanceledException => "连接超时，请检查服务器和端口。",
        MailKit.Security.AuthenticationException => "邮箱登录失败，请检查授权码和 SMTP 服务。",
        MailKit.Security.SslHandshakeException => "安全连接失败，请检查加密方式与端口。",
        CryptographicException => "授权码无法读取，请重新输入。",
        _=>ex.Message.Split('\n')[0].Trim()
    };
}
public static class SystemPower
{
    [StructLayout(LayoutKind.Sequential)] struct Input { public uint size,time; }
    [DllImport("user32.dll")] static extern bool GetLastInputInfo(ref Input data);
    [DllImport("user32.dll",SetLastError=true)] static extern bool LockWorkStation();
    internal static uint? InputTick(){
        var data=new Input{size=(uint)Marshal.SizeOf<Input>()};
        return GetLastInputInfo(ref data)?data.time:null;
    }
    public static DateTime LastInput(DateTime now)
    {
        var data=new Input{size=(uint)Marshal.SizeOf<Input>()};
        if(!GetLastInputInfo(ref data)) return now;
        return now.AddMilliseconds(-1d*unchecked((uint)Environment.TickCount64-data.time));
    }
    public static async Task Submit(Job job,bool force=false)
    {
        if(job==Job.锁屏) {
            if(!LockWorkStation()) throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
            return;
        }
        var arg=job switch { Job.关机=>force?"/s /f /t 0":"/s /t 0", Job.重启=>"/r /t 0", _=>throw new InvalidOperationException()};
        // Only the verified, single-use shutdown observer may request force.
        using var process=Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory,"shutdown.exe"),arg){
            UseShellExecute=false,CreateNoWindow=true,RedirectStandardError=true}) ?? throw new Exception("无法启动系统电源命令");
        var read=process.StandardError.ReadToEndAsync();
        await process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(18));
        if(process.ExitCode!=0) throw new Exception($"系统返回 {process.ExitCode}  {(await read).Trim()}");
    }
}
public sealed class Pomodoro
{
    public bool Rest, Running, OnHold;
    public DateTime Until;
    public int Total;
    TimeSpan remaining;
    public void Begin(bool rest,int minutes,DateTime now)
    {
        Rest=rest; Total=minutes*60;remaining=TimeSpan.FromSeconds(Total);
        Until=now+remaining; Running=true; OnHold=false;
    }
    public void Toggle(DateTime now)
    {
        if(!Running)return;
        if(OnHold) Until=now+remaining;
        else remaining=TimeSpan.FromSeconds(Seconds(now));
        OnHold=!OnHold;
    }
    public double Seconds(DateTime now)=>Math.Clamp((!Running||OnHold?remaining:Until-now).TotalSeconds,0,Total);
    public int Left(DateTime now) => (int)Math.Ceiling(Seconds(now));
    public void Reset() { Running=OnHold=false; }
    public bool Tick(DateTime now,Config data)
    {
        if(!Running||OnHold||Left(now)>0) return false;
        if(!Rest){ data.Minutes+=Total/60; data.Sessions++; }
        Reset(); return true;
    }
}
