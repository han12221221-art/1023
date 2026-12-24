using System.Diagnostics;
using System.Runtime.InteropServices;
namespace QingTime;

internal static class IdleRule
{
    internal static bool Update(Plan p,DateTime now,DateTime lastInput,bool locked,bool remote,DateTime pauseUntil)
    {
        if(!p.IdleLock||!p.Enabled||p.Paused)return false;
        bool hold=locked||now<pauseUntil||p.PauseForRemote&&remote;
        if(hold||p.Ready>now)p.Ready=now;
        var baseline=lastInput>p.Ready?lastInput:p.Ready;
        p.Due=p.AfterIdle(baseline);
        if(hold||p.Due>now)return false;
        p.Ready=now;p.Due=p.AfterIdle(now);
        return true;
    }
}
public sealed partial class Shell
{
    [DllImport("user32.dll")] static extern int GetSystemMetrics(int index);
    [DllImport("user32.dll")] static extern IntPtr OpenInputDesktop(uint flags,bool inherit,uint access);
    [DllImport("user32.dll")] static extern bool CloseDesktop(IntPtr desktop);
    bool remoteNow,lockBusy,locked;
    DateTime nextRemoteCheck,locksPaused;
    static bool DesktopLocked(){
        var h=OpenInputDesktop(0,false,0x0100);
        if(h==IntPtr.Zero)return true;
        CloseDesktop(h);return false;
    }
    static bool RemotePresent()
    {
        if(GetSystemMetrics(0x1000)!=0)return true;
        try{
            if(DesktopScreens.Active().Any(x=>x.Virtual))return true;
            // A resident client or service alone is not a connection.
            foreach(string name in new[]{"SunloginRemote","AweSunRemote","GameViewerRemote","UURemoteHost"}){
                var list=Process.GetProcessesByName(name);
                foreach(var p in list)p.Dispose();
                if(list.Length!=0)return true;
            }
        }catch{}
        return false;
    }
    void PauseLocks(){
        locksPaused=DateTime.Now.AddHours(1);
        Toast("自动锁屏暂停至 "+Fmt.Clock(locksPaused));
    }
    void RefreshIdle(Plan p,DateTime now)
    {
        p.Ready=now;
        if(p.Enabled&&!p.Paused)p.Due=p.AfterIdle(now);
    }
    string LockLabel(Plan p,DateTime now,bool shortText=false){
        if(locked)return "已锁定";
        if(locksPaused>now)return shortText?"暂时暂停":"暂停至 "+Fmt.Clock(locksPaused);
        if(remoteNow&&p.PauseForRemote)return shortText?"远程暂停":"远程会话或虚拟屏使用中";
        return (shortText?"":"距锁屏  ")+Fmt.Left(p,now);
    }
    void CheckLocks(DateTime now)
    {
        if(lockBusy||!db.Plans.Any(p=>p.IdleLock&&p.Enabled&&!p.Paused))return;
        if(now>=nextRemoteCheck){
            nextRemoteCheck=now.AddSeconds(3);
            remoteNow=RemotePresent();
        }
        locked=DesktopLocked();
        var input=SystemPower.LastInput(now);
        foreach(var p in db.Plans){
            if(!IdleRule.Update(p,now,input,locked,remoteNow,locksPaused))continue;
            if(p.PauseForRemote&&RemotePresent()){remoteNow=true;continue;}
            if(!p.Enabled||p.Paused||SystemPower.LastInput(DateTime.Now)>input.AddSeconds(1))continue;
            LockNow(p);break;
        }
    }
    async void LockNow(Plan plan)
    {
        lockBusy=true;
        try{
            await SystemPower.Submit(Job.锁屏);
            db.Record(plan.Name,"空闲 "+plan.IdleMinutes+" 分钟，已请求 Windows 锁屏");
        }catch{db.Record(plan.Name,"锁屏未成功，将重新检测空闲时间");}
        finally{
            foreach(var p in db.Plans.Where(p=>p.IdleLock))RefreshIdle(p,DateTime.Now);
            Save();lockBusy=false;
        }
    }
}
