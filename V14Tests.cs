using D=System.Drawing;
using System.Threading;
using System.Diagnostics;
namespace QingTime;
internal static partial class Verify
{
    static void LanguageTests(string dir,Action<bool,string> check)
    {
        using var gate=new ManualResetEventSlim();
        int attempts=0;
        var t=QuickCopy.Run(()=>{gate.Wait(2000);return Interlocked.Increment(ref attempts)==3;});
        check(!t.IsCompleted,"clipboard contention leaves caller free");
        gate.Set();
        check(t.GetAwaiter().GetResult()&&attempts==3,"short retries after busy clipboard");
        var release=Stopwatch.StartNew();
        check(!QuickCopy.Run(()=>false).GetAwaiter().GetResult()&&release.ElapsedMilliseconds<800,"bounded busy clipboard timeout");
        using var sample=ShotPixels.Blank(620,252);
        using(var g=D.Graphics.FromImage(sample)){
            g.Clear(D.Color.White);
            g.FillRectangle(D.Brushes.MidnightBlue,0,0,620,74);
            using var heading=new D.Font("Segoe UI",32,D.FontStyle.Bold,D.GraphicsUnit.Pixel);
            using var face=new D.Font("Segoe UI",26,D.FontStyle.Regular,D.GraphicsUnit.Pixel);
            g.DrawString("Open the calendar",heading,D.Brushes.White,28,13);
            g.DrawString("Select an image",face,D.Brushes.Black,28,98);
            g.DrawString("Welcome to the new version",face,D.Brushes.Black,28,164);
        }
        sample.Save(Path.Combine(dir,"source-en.png"),System.Drawing.Imaging.ImageFormat.Png);
        LineBox[] fixture={new("Open the calendar",new(30,22,287,34)),new("Select an image",new(31,102,190,28))};
        check(LocalLanguage.Pair(fixture)=="en_zh"&&LocalLanguage.Pair(new[]{new LineBox("开始截图",new())})=="zh_en","language selection based on text");
        if(!LocalLanguage.Available)return;
        var ct=CancellationToken.None;
        var native=Task.Run(()=>LocalLanguage.Recognize(sample,ct)).GetAwaiter().GetResult();
        var tess=Task.Run(()=>LocalLanguage.ByTesseract(sample,ct)).GetAwaiter().GetResult();
        File.WriteAllLines(Path.Combine(dir,"sources.txt"),tess.Select(l=>l.ToString()).Append("Local overlay").Concat(native.Lines.Select(l=>l.ToString())));
        check(tess.Any(v=>v.Text.Contains("calendar",StringComparison.OrdinalIgnoreCase)),"Tesseract English recognition");
        using var mixed=new D.Bitmap(Path.Combine(dir,"fixture.png"));
        var cn=Task.Run(()=>LocalLanguage.ByTesseract(mixed,ct)).GetAwaiter().GetResult();
        check(cn.Any(v=>v.Text.Contains("2026")&&v.Text.Contains("截图")),"Tesseract simplified Chinese and digits");
        check(native.Lines.Length>=3&&native.Lines.All(l=>new D.Rectangle(D.Point.Empty,sample.Size).Contains(l.Bounds)),"local OCR returns actual image coordinates");
        var src=native.Lines.Select(l=>l.Text).ToArray();
        var result=Task.Run(()=>LocalLanguage.Translate("en_zh",src,ct)).GetAwaiter().GetResult();
        check(result.Length==src.Length&&result.Any(v=>v.Contains("日历")),"offline English into Chinese");
        var opaques=new[]{"请打开日历。","2026","https://example.org","请打开日历。"};
        var other=Task.Run(()=>LocalLanguage.Translate("zh_en",opaques,ct)).GetAwaiter().GetResult();
        check(other[0].Contains("calendar",StringComparison.OrdinalIgnoreCase)&&other[0]==other[3]&&other[1]==opaques[1]&&other[2]==opaques[2],"offline Chinese into English, stable URLs, numbers and duplicate lines");
        var overlays=LocalLanguage.Layout(sample,native.Lines,result);
        check(overlays.Count>=2&&overlays[0].Paper.GetBrightness()<.5&&overlays[^1].Paper.GetBrightness()>.5,"contrast on dark and light source panels");
        using var target=(D.Bitmap)sample.Clone();
        foreach(var m in overlays)m.Apply(target);
        target.Save(Path.Combine(dir,"result-zh.png"),System.Drawing.Imaging.ImageFormat.Png);
        int changed=0,leaks=0,characters=0;
        for(int y=0;y<sample.Height;y++)for(int x=0;x<sample.Width;x++){
            var c=target.GetPixel(x,y);
            if(overlays[0].Bounds.Contains(x,y)&&c.GetBrightness()>.7)characters++;
            if(sample.GetPixel(x,y)==c)continue;
            changed++;if(!overlays.Any(m=>m.Bounds.Contains(x,y)))leaks++;
        }
        check(changed>150&&leaks==0&&characters>20,"translated pixels confined to original text areas");
        var desktop=ShotPixels.Blank(1070,624);
        using(var g=D.Graphics.FromImage(desktop)){g.Clear(D.Color.FromArgb(72,92,133));g.DrawImageUnscaled(sample,202,85);}
        using var editor=new RegionEditor(desktop,new(0,0,1070,624),EntryMode.Select,new Config(),(_,_)=>{},()=>{},true);
        editor.TranslationCheck(overlays,dir,check);
        editor.ReadingCheck(native,dir,check);
    }
}
internal sealed partial class RegionEditor
{
    internal void ExerciseMoves(Action<int,int,int,int> dragTo,Action<string> save,Action<bool,string> check)
    {
        var bar=Locate(area,CurrentMonitor(),scale);
        check(bar.cells[(int)BarItem.Read].Top>bar.cells[(int)BarItem.Accept].Bottom&&bar.cells[(int)BarItem.Read].Y==bar.cells[(int)BarItem.Translate].Y&&bar.cells[(int)BarItem.Retouch].Y==bar.cells[(int)BarItem.Translate].Y,"three commands directly in second row");
        ExecuteItem(BarItem.Move,default);
        var old=VisibleMarks().Single(m=>m.Type==CutTool.Arrow);
        dragTo(613,323,633,315);
        var arrow=VisibleMarks().Single(m=>m.Type==CutTool.Arrow);
        check(arrow.Start==new D.Point(old.Start.X+20,old.Start.Y-8)&&arrow.End==new D.Point(old.End.X+20,old.End.Y-8),"drag the whole arrow from its shaft");
        Undo();check(VisibleMarks().Single(m=>m.Type==CutTool.Arrow).Start==old.Start,"undo arrow move");
        Redo();
        var caption=new Mark(CutTool.Text,new(38,200),D.Color.FromArgb(237,72,44),4){Text="移动文字"};
        ApplyEdits(new(){caption});
        tool=CutTool.Text;
        dragTo(410,340,462,388);
        check(VisibleMarks().Single(m=>m.Type==CutTool.Text).Start==new D.Point(90,248),"drag text while text tool remains selected");
        Undo();check(VisibleMarks().Single(m=>m.Type==CutTool.Text).Start==caption.Start,"undo text move");
        Redo();
        ExecuteItem(BarItem.Move,default);
        var before=area;
        dragTo(790,206,803,222);
        check(area.X==before.X+13&&area.Y==before.Y+16&&VisibleMarks().Count()==6,"move selection after using other tools");
        check(VisibleMarks().Single(m=>m.Type==CutTool.Text).Start==new D.Point(77,232),"annotations stay pinned to their screen content");
        before=area;
        dragTo(area.Left,area.Top,area.Left-11,area.Top-8);
        check(area.Width==before.Width+11&&area.Height==before.Height+8&&VisibleMarks().Count()==6,"resize selection with existing edits");
        save("moved");
        dragTo(112,93,862,502);
        check(area==new D.Rectangle(112,93,750,409)&&VisibleMarks().Count()==6,"select another region with retained annotations");
    }
    internal void TranslationCheck(List<Mark> marks,string dir,Action<bool,string> check)
    {
        ChangeArea(new D.Rectangle(202,85,620,252));
        beforeTranslation=(D.Bitmap)source!.Clone();translationMarks=marks;
        pair="en_zh";ApplyEdits(marks);
        using var scene=ShotPixels.Blank(1070,624);using(var g=D.Graphics.FromImage(scene))RenderScene(g);
        scene.Save(Path.Combine(dir,"translated-bar.png"),System.Drawing.Imaging.ImageFormat.Png);
        check(HasTranslation&&Display!.Size==source.Size,"inline translation in original dimensions");
        ExecuteItem(BarItem.Translate,default);
        check(compareOriginal&&ReferenceEquals(Display,beforeTranslation),"show original image without another translation request");
        ExecuteItem(BarItem.Translate,default);check(!compareOriginal&&Display==preview,"restore translation instantly");
        Undo();check(!HasTranslation&&Display==source,"one undo restores source text");
        Redo();check(HasTranslation&&Display==preview,"redo translated layer");
    }
}
