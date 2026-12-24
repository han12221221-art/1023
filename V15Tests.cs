using D=System.Drawing;
using System.Net.Http;
using System.Threading;
namespace QingTime;

internal static partial class Verify
{
    sealed class TestModels:HttpMessageHandler
    {
        internal int Calls;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage req,CancellationToken token){
            if(req.Method!=HttpMethod.Get||req.RequestUri?.AbsoluteUri!="https://api.deepseek.com/models"||req.Content!=null||req.Headers.Authorization?.Scheme!="Bearer")throw new Exception("invalid probe");
            Calls++;
            return Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.OK){Content=new StringContent("""{"data":[{"id":"deepseek-flash"}]}""")});
        }
    }
    static void NewChecks(Action<bool,string> check)
    {
        var now=new DateTime(2026,12,24,23,0,0);
        var p=new Plan{Job=Job.锁屏,Repeat=Pattern.空闲,IdleMinutes=7};
        p.Arm(now);
        bool Tick(int elapsed,int previous=0,bool remote=false,bool locked=false)=>
            IdleRule.Update(p,now.AddMinutes(elapsed),now.AddMinutes(previous),locked,remote,default);
        check(!Tick(6)&&!Tick(7,1)&&Tick(8,1),"idle lock resets on input and accepts custom minutes");
        check(!Tick(9)&&!Tick(16,0,true)&&!Tick(21)&&Tick(23),"remote hold restarts idle clock");
        check(!Tick(30,0,false,true)&&!Tick(31),"no repeated lock on locked desktop");
        check(!IdleRule.Update(p,now.AddMinutes(60),now,false,false,now.AddHours(2)),"manual remote hold");
        p.SetDue(default,now);check(!Tick(80),"disabled idle plan cannot lock");
        p.IdleMinutes=int.MaxValue;p.Arm(now);
        check(p.Due>now,"large custom interval is safe");
        var cfg=new Config{Plans=new(){p}};
        check(!cfg.ReserveNight(now),"mail off by default");
        cfg.Mail.Enabled=true;cfg.Plans.Clear();
        check(cfg.ReserveNight(now),"11pm reminder without any plan");
        var ticket=new ShutdownObserver.Ticket(Guid.NewGuid(),now,500,82,true);
        var proof=new ShutdownObserver.Evidence(1,true,true,true,new[]{"sample.exe"});
        bool Retry(ShutdownObserver.Evidence e,long ms=61000,uint? key=82,bool armed=true,bool busy=false)=>
            ShutdownObserver.CanRetry(ticket,e,ms,key,busy,armed);
        check(Retry(proof)&&!Retry(proof,59999)&&!Retry(proof,120000),"single bounded shutdown retry window");
        check(!Retry(proof with{Failed=false})&&!Retry(proof with{Veto=false})&&!Retry(proof with{Requests=2})&&!Retry(proof with{Shutdown=false}),"no force without matching unambiguous shutdown and veto");
        check(!Retry(proof,key:85)&&!Retry(proof,key:null)&&!Retry(proof,armed:false)&&!Retry(proof,busy:true),"cancel on input, no sensor, shutdown in progress or disarm");
        check(!ShutdownObserver.CanRetry(ticket with{Retry=false},proof,61000,82,false,true),"respect force opt-out");
        check(!new DesktopScreen("Virtual display","x","token",17,(IntPtr)1).External&&
            !new DesktopScreen("Internal","y","token",6,(IntPtr)1).External,"virtual and internal panels excluded");
        check(PhysicalWake.PhysicalBus(new[]{@"HID\DEV",@"USB\VID_1234",@"PCI\USB"})&&
            !PhysicalWake.PhysicalBus(new[]{@"HID\DEV",@"ROOT\VIRTUAL"})&&!PhysicalWake.PhysicalBus(new[]{@"RDP_KBD"}),"raw input physical ancestry gate");
        var probe=new TestModels();using var test=new HttpClient(probe);
        var msg=Task.Run(()=>ClipAI.Probe(ClipAI.Protect("offline-fixture-only"),CancellationToken.None,test)).GetAwaiter().GetResult();
        check(msg.Contains("连接成功")&&probe.Calls==1,"connection test sends no user content, one mock GET");
    }
}
internal sealed partial class RegionEditor
{
    internal void ReadingCheck(LocalReading reading,string dir,Action<bool,string> check){
        ChangeArea(new D.Rectangle(202,85,620,252));
        var layer=readLayer=new(reading);
        var row=reading.Lines.First(x=>x.Text.Contains("calendar",StringComparison.OrdinalIgnoreCase));
        check(row.Letters.Length>10&&row.Letters.All(l=>l.Area.Width>0&&l.Area.Height>0),"symbol coordinates provided by Tesseract");
        var start=row.Text.IndexOf("calendar",StringComparison.OrdinalIgnoreCase);
        var a=row.Letters.First(l=>l.Index==start);var b=row.Letters.First(l=>l.Index==start+7);
        var left=layer.Hit(a.Area.Location,true)!;var right=layer.Hit(new D.Point(b.Area.Left+b.Area.Width/2,b.Area.Top+b.Area.Height/2),true)!;
        layer.Select(right,left);
        var point=new D.Point(b.Area.Right+area.X,b.Area.Bottom+area.Y);
        textAnchor=left;
        ReadUp(new System.Windows.Forms.MouseEventArgs(System.Windows.Forms.MouseButtons.Left,1,point.X-2,point.Y-1,0));
        check(!quickButton.IsEmpty&&ReadHit(quickButton.Location)==3,"floating copy control beside selection");
        layer.Select(right,left);
        check(layer.Selected.Equals("calendar",StringComparison.OrdinalIgnoreCase),"reverse drag copies just selected word");
        using var scene=ShotPixels.Blank(1070,624);using(var g=D.Graphics.FromImage(scene))RenderScene(g);
        scene.Save(Path.Combine(dir,"in-place.png"),D.Imaging.ImageFormat.Png);
        layer.All();check(layer.Selected==reading.Text,"copy all retains line breaks");
        LeaveReading();check(readLayer==null&&source!=null,"leave reading without losing capture");
    }
}
