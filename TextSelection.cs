using D=System.Drawing;
using F=System.Windows.Forms;
namespace QingTime;

internal sealed class ReadLayer
{
    internal readonly LocalReading Reading;
    // Offsets index the same strings used for copying. Spaces and multi-unit
    // symbols are preserved without assuming a fixed font size.
    internal readonly List<Letter> Glyphs=new();
    internal int First,After;
    internal string Selected=>Reading.Text[First..After];
    internal ReadLayer(LocalReading reading){
        Reading=reading;
        int offset=0;
        foreach(var line in reading.Lines){
            if(line.Letters.Length==0)Glyphs.Add(new(offset,line.Text.Length,line.Bounds));
            else foreach(var l in line.Letters)Glyphs.Add(l with{Index=l.Index+offset});
            offset+=line.Text.Length+Environment.NewLine.Length;
        }
    }
    internal Letter? Hit(D.Point p,bool nearest)
    {
        Letter? best=null;double score=double.MaxValue;
        foreach(var l in Glyphs){
            var b=l.Area;
            int dx=Math.Max(0,Math.Max(b.Left-p.X,p.X-b.Right));
            int dy=Math.Max(0,Math.Max(b.Top-p.Y,p.Y-b.Bottom));
            if(!nearest&&(dx>Math.Max(4,b.Height/2)||dy>Math.Max(4,b.Height/2)))continue;
            double d=dx*dx+4d*dy*dy;
            if(d<score){score=d;best=l;}
            if(d==0)break;
        }
        return best;
    }
    internal void Select(Letter a,Letter b){
        First=Math.Min(a.Index,b.Index);After=Math.Max(a.Index+a.Count,b.Index+b.Count);
    }
    internal void All(){First=0;After=Reading.Text.Length;}
}
internal sealed partial class RegionEditor
{
    ReadLayer? readLayer;
    Letter? textAnchor;
    int textCommand=-1;
    D.Rectangle quickButton;
    bool copyingText;
    async void ReadHere()
    {
        if(processing||Display==null||readLayer!=null)return;
        var token=lifetime.Token;
        processing=true;hover=null;hints.Stop();hint="Tesseract 正在本机识别…    Esc 取消";Invalidate();
        try{
            using var snapshot=(D.Bitmap)Display.Clone();
            var read=await Task.Run(()=>LocalLanguage.Recognize(snapshot,token),token);
            if(!token.IsCancellationRequested)readLayer=new(read);
        }catch{
            if(!token.IsCancellationRequested)readLayer=new(new(Array.Empty<LineBox>(),true));
        }finally{
            processing=false;hint="";if(!IsDisposed)Invalidate();
        }
    }
    void LeaveReading(){
        textAnchor=null;readLayer=null;quickButton=D.Rectangle.Empty;textCommand=-1;
        Capture=false;hint="";tool=CutTool.Move;Invalidate();
    }
    D.Rectangle ReadBar(D.Rectangle monitor)
    {
        int w=Math.Min(monitor.Width-S(14),S(436)),h=S(72);
        int x=Math.Clamp(area.Right-w,monitor.Left+S(6),monitor.Right-w-S(6));
        int y=area.Bottom+S(10);
        if(y+h>=monitor.Bottom)y=area.Top-h-S(10);
        if(y<monitor.Top)y=monitor.Bottom-h-S(7);
        return new(x,y,w,h);
    }
    D.Rectangle ReadCell(D.Rectangle bar,int index)=>new(bar.X+S(6)+index*(bar.Width-S(12))/3,
        bar.Top+S(6),(bar.Width-S(12))/3-S(3),S(34));
    int ReadHit(D.Point point){
        if(quickButton.Contains(point))return 3;
        var bar=ReadBar(CurrentMonitor());
        for(int i=0;i<3;i++)if(ReadCell(bar,i).Contains(point))return i;
        return bar.Contains(point)?4:-1;
    }
    void ReadDown(F.MouseEventArgs e){
        if(copyingText)return;
        if(e.Button==F.MouseButtons.Right){LeaveReading();return;}
        if(e.Button!=F.MouseButtons.Left)return;
        var layer=readLayer!;
        textCommand=ReadHit(e.Location);
        if(textCommand>=0)return;
        quickButton=D.Rectangle.Empty;
        layer.First=layer.After=0;
        if(area.Contains(e.Location)){
            textAnchor=layer.Hit(ImagePoint(e.Location),false);
            if(textAnchor!=null){
                layer.Select(textAnchor,textAnchor);Capture=true;
            }
        }
        Invalidate();
    }
    void ReadMove(F.MouseEventArgs e){
        Cursor=ReadHit(e.Location)>=0?F.Cursors.Hand:F.Cursors.IBeam;
        if(textAnchor!=null&&readLayer!.Hit(ImagePoint(e.Location),true) is {} b){
            readLayer.Select(textAnchor,b);Invalidate();
        }
    }
    void ReadUp(F.MouseEventArgs e){
        if(copyingText)return;
        var layer=readLayer!;
        var id=textCommand;textCommand=-1;
        if(id>=0){
            if(ReadHit(e.Location)!=id)return;
            if(id==0)CopyRead(true);
            if(id==1)Assistant(CloudJob.Read,layer.Reading,true);
            if(id==2)LeaveReading();
            if(id==3)CopyRead(false);
            return;
        }
        if(textAnchor==null)return;
        if(layer.Hit(ImagePoint(e.Location),true) is {} b)layer.Select(textAnchor,b);
        textAnchor=null;Capture=false;
        var m=CurrentMonitor();var bar=ReadBar(m);
        int w=S(96),h=S(34);
        int x=Math.Clamp(e.X+S(4),m.Left+4,Math.Max(m.Left+4,m.Right-w-4)),y=e.Y+S(14);
        quickButton=new(x,y,w,h);
        if(quickButton.IntersectsWith(bar)||quickButton.Bottom>m.Bottom)quickButton.Y=Math.Max(m.Top,e.Y-h-S(15));
        if(quickButton.IntersectsWith(bar))quickButton.Y=bar.Bottom+2;
        Invalidate();
    }
    void ReadKey(F.KeyEventArgs e){
        if(copyingText)return;
        if(e.KeyCode==F.Keys.Escape){LeaveReading();return;}
        if(e.Control&&e.KeyCode==F.Keys.A){readLayer!.All();Invalidate();}
        if((e.Control&&e.KeyCode==F.Keys.C)||e.KeyCode==F.Keys.Enter)CopyRead(false);
    }
    async void CopyRead(bool all){
        if(copyingText||readLayer==null)return;
        string value=all||readLayer.First==readLayer.After?readLayer.Reading.Text:readLayer.Selected;
        if(value.Length==0){Notify("没有可复制的文字");return;}
        copyingText=true;
        bool ok=await QuickCopy.Text(Handle,value);
        if(IsDisposed)return;
        copyingText=false;
        if(ok)Close();else Notify("剪贴板正忙，请重试");
    }
    void DrawReading(D.Graphics g,D.Rectangle m){
        var layer=readLayer!;
        D.Rectangle Project(D.Rectangle r){
            double sx=area.Width/(double)source!.Width,sy=area.Height/(double)source.Height;
            return D.Rectangle.FromLTRB(area.X+(int)(r.Left*sx),area.Y+(int)(r.Top*sy),
                area.X+(int)Math.Ceiling(r.Right*sx),area.Y+(int)Math.Ceiling(r.Bottom*sy));
        }
        var clip=g.Save();g.SetClip(area);
        using(var dim=new D.SolidBrush(D.Color.FromArgb(134,11,22,41)))g.FillRectangle(dim,area);
        foreach(var line in layer.Reading.Lines){
            var rect=Project(line.Bounds);rect.Inflate(S(3),S(3));
            var state=g.Save();
            using var path=Round(rect,S(3));
            g.SetClip(path,D.Drawing2D.CombineMode.Intersect);
            if(area.Size==Display!.Size)g.DrawImageUnscaled(Display,area.Location);
            else g.DrawImage(Display,area);
            g.Restore(state);
        }
        using(var selected=new D.SolidBrush(D.Color.FromArgb(119,65,169,255))){
            D.Rectangle run=D.Rectangle.Empty;
            foreach(var l in layer.Glyphs)if(l.Index>=layer.First&&l.Index<layer.After){
                var box=Project(l.Area);box.Inflate(0,S(2));
                if(!run.IsEmpty&&(box.Right<run.Left||box.Top>=run.Bottom||box.Bottom<=run.Top||box.Left-run.Right>S(16))){
                    g.FillRectangle(selected,run);run=D.Rectangle.Empty;
                }
                run=run.IsEmpty?box:D.Rectangle.Union(run,box);
            }
            if(!run.IsEmpty)g.FillRectangle(selected,run);
        }
        g.Restore(clip);
        using var border=new D.Pen(turquoise,S(2));g.DrawRectangle(border,area);
        var bar=ReadBar(m);
        Tile(g,bar,S(11),D.Color.White);
        using var format=new D.StringFormat{Alignment=D.StringAlignment.Center,LineAlignment=D.StringAlignment.Center,FormatFlags=D.StringFormatFlags.NoWrap};
        void Button(D.Rectangle box,string text,bool main=false){
            Tile(g,box,S(7),main?D.Color.FromArgb(30,106,245):D.Color.FromArgb(237,244,254));
            using var brush=new D.SolidBrush(main?D.Color.White:dark);
            g.DrawString(text,box.Width<S(110)?smallFont:uiFont,brush,box,format);
        }
        Button(ReadCell(bar,0),"复制全部",true);
        Button(ReadCell(bar,1),"AI 重新识别");
        Button(ReadCell(bar,2),"返回截图");
        if(quickButton.Width>0)Button(quickButton,"复制选中",true);
        using var hintBrush=new D.SolidBrush(dark);
        g.DrawString(layer.Glyphs.Count>0?"拖选后按 Ctrl + C  ·  点击 AI 才发送选区到 DeepSeek":"未识别到文字  ·  点击 AI 才发送选区到 DeepSeek",
            smallFont,hintBrush,new D.Rectangle(bar.X,bar.Y+S(41),bar.Width,S(26)),format);
        if(hint!="")Label(g,hint,m.X+S(12),m.Y+S(10),m);
    }
}
