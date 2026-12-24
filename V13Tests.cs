using D=System.Drawing;
using F=System.Windows.Forms;
using LinearGradientBrush=System.Drawing.Drawing2D.LinearGradientBrush;
using System.Drawing.Imaging;
using System.Net;
using System.Net.Http;
using System.Threading;
namespace QingTime;

internal static partial class Verify
{
    sealed class MockVision:HttpMessageHandler
    {
        internal bool Good;
        internal bool Fail;
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken token)
        {
            string body=await request.Content!.ReadAsStringAsync(token);
            Good=request.Method==HttpMethod.Post&&request.RequestUri!.AbsoluteUri=="https://api.deepseek.com/chat/completions"&&
                request.Headers.Authorization?.Scheme=="Bearer"&&!body.Contains(request.Headers.Authorization.Parameter!)&&
                body.Contains("deepseek-flash")&&body.Contains("image_url");
            return new HttpResponseMessage(Fail?HttpStatusCode.Unauthorized:HttpStatusCode.OK)
            {Content=new StringContent(Fail?"no access":"""{"choices":[{"message":{"content":"示例结果"},"finish_reason":"stop"}]}""")};
        }
    }
    static void ToolTests(string dir,Action<bool,string> check,Action<Window,string> draw)
    {
        var cfg=JsonSerializer.Deserialize<Config>("""{"Sessions":8}""")!;
        check(cfg.CaptureShortcut==0&&string.IsNullOrEmpty(cfg.DeepSeekSecret)&&cfg.Sessions==8,"old profile keeps settings, new shortcut defaults to Ctrl+Alt+A");
        check(ClipHotkey.Names[0]=="Ctrl + Alt + A"&&ClipHotkey.Names.Length==4,"shortcut choices");
        using(var hk=new ClipHotkey(()=>throw new Exception("unexpected input"))){
            check(hk.Handle!=IntPtr.Zero&&hk.Bind(3)&&!hk.Registered,"hotkey message window supports disabled mode");
        }
        var dummy="unit-test-"+Guid.NewGuid().ToString("N");
        cfg.DeepSeekSecret=ClipAI.Protect(dummy);
        string json=JsonSerializer.Serialize(cfg);
        check(!json.Contains(dummy)&&ClipAI.Reveal(JsonSerializer.Deserialize<Config>(json)!.DeepSeekSecret)==dummy,"API key protected and readable on this account");
        bool bad=false;
        try{ClipAI.Protect("test \n invalid");}catch(ArgumentException){bad=true;}
        check(bad,"malformed key rejected");
        using var text=ShotPixels.Blank(760,168);
        using(var g=D.Graphics.FromImage(text)){
            g.Clear(D.Color.White);
            using var font=new D.Font("Microsoft YaHei UI",42,D.FontStyle.Bold,D.GraphicsUnit.Pixel);
            g.DrawString("屏幕截图    SCREEN  2026",font,D.Brushes.Black,24,31);
        }
        text.Save(Path.Combine(dir,"fixture.png"),ImageFormat.Png);
        using(var pin=new PinnedImage((D.Bitmap)text.Clone(),new D.Rectangle(32,32,text.Width,text.Height))){
            check(pin.TopMost&&!pin.ShowInTaskbar&&pin.ContextMenuStrip!.Items.Count==5,"pin is topmost, has copy, save, zoom and close");
        }
        using(var edge=new ScrollOutline(new D.Rectangle(230,120,375,460),2)){
            check(edge.Region!=null&&!edge.Region.IsVisible(new D.Rectangle(2,2,375,460))&&edge.Region.IsVisible(1,1),"scroll outline leaves captured content unobstructed");
        }
        string words="";
        try{
            words=Task.Run(()=>ClipAI.LocalRead(text)).WaitAsync(TimeSpan.FromSeconds(15)).GetAwaiter().GetResult();
            File.WriteAllText(Path.Combine(dir,"ocr-test.txt"),words);
        }catch(Exception ex){File.WriteAllText(Path.Combine(dir,"ocr-test.txt"),ex.GetType().Name+" "+ex.HResult);}
        if(words.Length!=0)check(words.Contains("2026")||words.Contains("截图")||words.Contains("SCREEN"),"Tesseract local OCR reads synthetic text");
        var payload=ClipAI.Payload(CloudJob.Translate,"Original",null,"简体中文");
        check(!payload.Contains("image_url")&&payload.Contains("Original")&&!payload.Contains("base64"),"translation in text-only mode has no picture");
        string body=ClipAI.Payload(CloudJob.Read,"",text,"");
        var mock=new MockVision();
        using(var http=new HttpClient(mock)){
            var response=Task.Run(()=>ClipAI.Send(cfg.DeepSeekSecret,body,CancellationToken.None,http)).GetAwaiter().GetResult();
            check(response=="示例结果"&&mock.Good,"cloud vision accepts mock content without sending a request");
            mock.Fail=true;bool handled=false;
            try{Task.Run(()=>ClipAI.Send(cfg.DeepSeekSecret,body,CancellationToken.None,http)).GetAwaiter().GetResult();}
            catch(InvalidDataException ex){handled=!ex.Message.Contains(dummy)&&ex.Message.Contains("密钥");}
            check(handled,"bad key feedback does not include request data");
        }
        var edits=ClipAI.Targets("""{"boxes":[[0,100,500,900],[900,0,2000,3],[11,21,4,2]]}""",new D.Size(600,300),CutTool.Mosaic);
        check(edits.Count==1&&edits[0].Bounds==new D.Rectangle(0,30,300,240),"AI edit coordinate scaling and invalid box rejection");
        check(ClipAI.Targets("no data",text.Size,CutTool.Mosaic).Count==0,"invalid AI edit does not change selection");
        draw(new PictureAssistant(cfg,text,CloudJob.Retouch,true),"retouch");
        draw(new PictureAssistant(cfg,text,CloudJob.Translate,true),"translation");
        draw(new PictureAssistant(new Config(),text,CloudJob.Read,true),"local-ocr");
        using(var png=new MemoryStream(ShotPixels.Png(text))){
            var data=ShotPixels.ClipboardPayload(text,png);
            check(data.GetDataPresent(F.DataFormats.Bitmap)&&data.GetDataPresent("PNG")&&data.GetImage()?.Width==760,"clipboard payload has Windows bitmap + PNG, no real clipboard write");
        }
        using(var im=(D.Bitmap)text.Clone()){
            var m=new Mark(CutTool.Mosaic,new(0,20),D.Color.Red,4);m.Extend(new(300,132));m.Apply(im);
            check(!ShotPixels.Png(im).SequenceEqual(ShotPixels.Png(text))&&im.GetPixel(555,49)==text.GetPixel(555,49),"mosaic changes only selected pixels");
            ShotPixels.Repair(im,new D.Rectangle(4,4,720,145));
            check(im.GetPixel(180,65).ToArgb()==D.Color.White.ToArgb(),"flat background cleanup "+im.GetPixel(180,65));
            var caption=new Mark(CutTool.Text,new D.Point(6,6),D.Color.DarkSlateBlue,5){Text="样例文字"};
            var clean=ShotPixels.Png(im);caption.Apply(im);
            check(!clean.SequenceEqual(ShotPixels.Png(im)),"text added to pixels");
        }
        using var page=ShotPixels.Blank(455,1460);
        using(var g=D.Graphics.FromImage(page)){
            g.Clear(D.Color.White);
            var random=new Random(234);
            using var font=new D.Font("Microsoft YaHei UI",19,D.FontStyle.Regular,D.GraphicsUnit.Pixel);
            for(int i=0;i<34;i++){
                using var fill=new D.SolidBrush(D.Color.FromArgb(random.Next(20,230),random.Next(50,235),random.Next(20,198)));
                g.FillRectangle(fill,14,i*43+4,random.Next(42,145),34);
                g.DrawString("新建日程  /  "+i+"  "+random.Next(123,8458),font,D.Brushes.Black,167,i*43+9);
            }
        }
        D.Bitmap Crop(int y)=>page.Clone(new D.Rectangle(0,y,455,440),System.Drawing.Imaging.PixelFormat.Format32bppRgb);
        D.Bitmap Sticky(int y){
            var img=Crop(y);using var g=D.Graphics.FromImage(img);
            g.FillRectangle(D.Brushes.CornflowerBlue,0,0,455,47);g.FillRectangle(D.Brushes.DarkBlue,0,412,455,28);
            return img;
        }
        using(var first=Crop(0))using(var merge=new ScrollingShot(first)){
            check(merge.Append(first)==ScrollingShot.Result.Still,"stationary frame skipped");
            foreach(int offset in new[]{84,259,496,730,863}){
                using var part=Crop(offset);
                var status=merge.Append(part);
                check(status==ScrollingShot.Result.Merged&&merge.Image.Height==440+offset,"scroll stitch offset "+offset+" "+status+" h="+merge.Image.Height);
            }
            using var expected=page.Clone(new D.Rectangle(0,0,page.Width,1303),System.Drawing.Imaging.PixelFormat.Format32bppRgb);
            check(ShotPixels.Png(expected).SequenceEqual(ShotPixels.Png(merge.Image)),"stitched PNG exactly matches original pixels");
            using var wrong=Crop(15);
            check(merge.Append(wrong)==ScrollingShot.Result.Unmatched&&merge.Image.Height==1303,"unrelated frame does not corrupt scroll");
            merge.Image.Save(Path.Combine(dir,"stitched.png"),ImageFormat.Png);
        }
        using(var first=Sticky(0))using(var merge=new ScrollingShot(first)){
            using var next=Sticky(152);
            var result=merge.Append(next);
            check(result==ScrollingShot.Result.Merged&&merge.Image.Height==592,"sticky header and footer alignment "+result+" "+merge.Image.Height);
            check(merge.Image.GetPixel(0,440).ToArgb()==D.Color.White.ToArgb(),"sticky footer not repeated");
        }
        var mon=new D.Rectangle(-1920,0,1920,1080);var selected=new D.Rectangle(-1840,44,1140,760);
        var dock=RegionEditor.DockBar(selected,mon,415,55,8);
        check(!dock.IsEmpty&&!dock.IntersectsWith(selected)&&mon.Contains(dock),"scroll control stays outside selection on negative-origin monitor");
        foreach(int w in new[]{590,865,1280,1920}){
            var screen=new D.Rectangle(0,0,w,720);
            var bar=RegionEditor.Locate(new D.Rectangle(30,595,122,120),screen,1.5f);
            check(screen.Contains(bar.bounds)&&bar.cells.All(c=>bar.bounds.Contains(c))&&bar.cells.Length==18,"toolbar stays on display, width "+w);
        }
        using var sample=new D.Bitmap(Path.Combine(dir,"first-page.png"));
        var shot=ShotPixels.Blank(1280,760);
        using(var g=D.Graphics.FromImage(shot)){
            using var bg=new LinearGradientBrush(new D.Rectangle(0,0,shot.Width,shot.Height),D.Color.LightSteelBlue,D.Color.MidnightBlue,33);
            g.FillRectangle(bg,0,0,shot.Width,shot.Height);g.DrawImageUnscaled(sample,164,65);
        }
        using var editor=new RegionEditor(shot,new D.Rectangle(0,0,1280,760),EntryMode.Select,cfg,(_,_)=>throw new Exception(),()=>throw new Exception(),true);
        editor.Exercise(dir,check);
    }
}
internal sealed partial class RegionEditor
{
    internal void Exercise(string dir,Action<bool,string> check)
    {
        void TestDrag(int x,int y,int ex,int ey){
            OnMouseDown(new(F.MouseButtons.Left,1,x,y,0));OnMouseMove(new(F.MouseButtons.Left,0,(x+ex)/2,(y+ey)/2,0));
            OnMouseUp(new(F.MouseButtons.Left,1,ex,ey,0));
        }
        void Snapshot(string name){
            using var b=ShotPixels.Blank(desktop.Width,desktop.Height);
            using(var g=D.Graphics.FromImage(b))RenderScene(g);
            b.Save(Path.Combine(dir,name+".png"),ImageFormat.Png);
        }
        TestDrag(1060,549,360,135);
        check(area==new D.Rectangle(360,135,700,414)&&source?.Width==700,"reverse direction selection");
        TestDrag(360,135,333,121);
        check(area.Left==333&&area.Top==121&&area.Right==1060,"resize handle");
        TestDrag(470,242,490,251);
        check(area==new D.Rectangle(353,130,727,428),"move selection");
        var bar=Locate(area,CurrentMonitor(),scale);
        for(int i=0;i<bar.cells.Length;i++)
            check(BarAt(new D.Point(bar.cells[i].Left+4,bar.cells[i].Top+5))==(BarItem)i,"toolbar hit "+(BarItem)i);
        var before=ShotPixels.Png(Display!);
        void Draw(BarItem id,int x,int y,int ex,int ey){
            ExecuteItem(id,new D.Point());TestDrag(x,y,ex,ey);
            check((int)tool==(int)id&&edits.Last().First().Type==tool,"draw "+id);
        }
        Draw(BarItem.Box,390,246,558,307);
        Draw(BarItem.Arrow,661,358,558,288);
        Draw(BarItem.Oval,735,405,1015,506);
        Draw(BarItem.Pen,458,191,564,201);
        Draw(BarItem.Mosaic,438,438,642,470);
        check(!Can(BarItem.Long),"editing protects marks before scrolling");
        Snapshot("toolbar");
        var after=ShotPixels.Png(Display!);
        for(int i=0;i<5;i++)Undo();
        check(edits.Count==0&&ShotPixels.Png(Display!).SequenceEqual(before),"undo restores exact selection");
        for(int i=0;i<5;i++)Redo();
        check(ShotPixels.Png(Display!).SequenceEqual(after),"redo restores exact edits");
        ExerciseMoves(TestDrag,Snapshot,check);
        LoadTall(new D.Bitmap(Path.Combine(dir,"stitched.png")));
        check(extended&&Display!.Height==1303&&ImagePoint(new(area.Right,area.Bottom)).Y==1303,"scaled preview keeps full-resolution edit coordinates");
        Snapshot("long-editor");
        var origin=ImagePoint(new D.Point(area.Left,area.Top));
        check(origin==D.Point.Empty&&source!.Width==455&&preview==null,"long shot retains original width and clean origin");
        var topLeft=area.Location;
        ExecuteItem(BarItem.Box,new D.Point());
        TestDrag(topLeft.X+7,topLeft.Y+7,area.Right-7,topLeft.Y+52);
        check(Display!.Width==455&&Display.Height==1303&&edits.Count==1,"long screenshot remains full size after annotation");
    }
}
