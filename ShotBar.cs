using D=System.Drawing;
using F=System.Windows.Forms;
using System.Drawing.Drawing2D;

namespace QingTime;
internal sealed partial class RegionEditor
{
    static readonly D.Color turquoise=D.Color.FromArgb(0,206,159),dark=D.Color.FromArgb(36,55,80);
    static readonly string[] Tips={
        "移动选区 · 也可拖动文字和箭头","矩形标记","椭圆标记","箭头","画笔","添加文字","马赛克 · 框选打码","颜色与线宽",
        "撤销  Ctrl + Z","重做  Ctrl + Y","滚动截图 · 先拼接再标记","另存为  Ctrl + S","置顶并复制  P","取消  Esc","完成并复制  Enter",
        "在本机提取文字","中英原位翻译 · 优先本机处理","智能修图 · 发送前会确认","直接复制全部译文","更换中英翻译方向","AI 精准翻译 · 点击发送原文到 DeepSeek，可能计费"};
    int S(double n)=>(int)Math.Round(n*scale);
    static GraphicsPath Round(D.Rectangle rect,int r)
    {
        var g=new GraphicsPath();var a=rect.Left;var b=rect.Top;var c=rect.Right;var d=rect.Bottom;
        int k=Math.Max(1,Math.Min(2*r,Math.Min(rect.Width,rect.Height)));
        g.AddArc(a,b,k,k,180,90);g.AddArc(c-k,b,k,k,270,90);g.AddArc(c-k,d-k,k,k,0,90);g.AddArc(a,d-k,k,k,90,90);g.CloseFigure();return g;
    }
    static void Tile(D.Graphics g,D.Rectangle rect,int radius,D.Color color)
    {
        using var path=Round(rect,radius);using var brush=new D.SolidBrush(color);g.FillPath(brush,path);
    }
    internal static (D.Rectangle bounds,D.Rectangle[] cells) Locate(D.Rectangle a,D.Rectangle monitor,float factor,bool translated=false)
    {
        int U(double x)=>Math.Max(1,(int)Math.Round(x*factor));
        int[] widths=Enumerable.Repeat(U(39),15).ToArray();widths[14]=U(78);
        int pad=U(7),gap=U(9),height=U(38);
        int maxWidth=Math.Max(U(112),monitor.Width-2*gap);
        int x=pad,y=pad,w=0;
        D.Rectangle[] cells=new D.Rectangle[widths.Length+(translated?6:3)];
        for(int i=0;i<widths.Length;i++){
            if(i is 8 or 10 or 13)x+=pad;
            if(x+widths[i]+pad>maxWidth&&i!=0){x=pad;y+=height+U(3);}
            cells[i]=new D.Rectangle(x,y,widths[i],height);
            x+=widths[i];w=Math.Max(w,x+pad);
        }
        int second=y+height+U(8);
        int cols=translated&&w>=U(586)?6:3;
        for(int i=widths.Length;i<cells.Length;i++){
            int index=i-widths.Length;
            int left=pad+(w-2*pad)*(index%cols)/cols;
            int end=pad+(w-2*pad)*(1+index%cols)/cols;
            cells[i]=new D.Rectangle(left,second+(index/cols)*U(36),end-left,U(34));
        }
        int h=cells[^1].Bottom+pad;
        int l=Math.Clamp(a.Right-w,monitor.Left+gap,Math.Max(monitor.Left+gap,monitor.Right-w-gap));
        int t=a.Bottom+gap;
        if(t+h>monitor.Bottom-gap)t=a.Top-h-gap;
        if(t<monitor.Top+gap)t=monitor.Bottom-h-gap;
        for(int i=0;i<cells.Length;i++)cells[i].Offset(l,t);
        return (new D.Rectangle(l,t,w,h),cells);
    }
    BarItem? BarAt(D.Point p)
    {
        var bar=Locate(area,CurrentMonitor(),scale,HasTranslation);
        for(int i=0;i<bar.cells.Length;i++)if(bar.cells[i].Contains(p))return (BarItem)i;
        return null;
    }
    bool Can(BarItem kind)=>kind switch{
        BarItem.Undo=>edits.Count!=0,BarItem.Redo=>redo.Count!=0,BarItem.Long=>!extended&&edits.Count==0,_=>true
    };
    protected override void OnPaintBackground(F.PaintEventArgs pevent){}
    protected override void OnPaint(F.PaintEventArgs e)
    {
        base.OnPaint(e);
        RenderScene(e.Graphics);
    }
    internal void RenderScene(D.Graphics g)
    {
        var saved=g.Save();
        g.DrawImageUnscaled(desktop,0,0);
        using(var dim=new D.SolidBrush(D.Color.FromArgb(116,6,16,32)))g.FillRectangle(dim,0,0,desktop.Width,desktop.Height);
        var monitor=CurrentMonitor();
        g.SmoothingMode=SmoothingMode.AntiAlias;
        if(area.Width<2||area.Height<2){
            string message=entry switch{EntryMode.Long=>"框选可滚动的内容区域，避开固定标题栏",EntryMode.Read=>"框选要提取的文字",EntryMode.Translate=>"框选要翻译的文字",_=>"按住鼠标左键框选  ·  Ctrl + A 全屏  ·  Esc 取消"};
            Label(g,message,mouse.X+S(17),mouse.Y+S(21),monitor);
            g.Restore(saved);return;
        }
        var clip=g.Save();
        g.SetClip(area);
        if(drag is >=0 and <=9||Display==null){
            g.DrawImageUnscaled(desktop,0,0);
            if(drag is >=0 and <=9&&edits.Count>0){
                var shift=g.Save();g.TranslateTransform(initial.X,initial.Y);
                foreach(var m in VisibleMarks())m.Paint(g,true);
                g.Restore(shift);
            }
        }
        else{
            var shown=drag==11&&dragBase!=null?dragBase:Display;
            if(area.Size==shown.Size)g.DrawImageUnscaled(shown,area.Location);
            else{
                g.InterpolationMode=InterpolationMode.HighQualityBilinear;
                g.DrawImage(shown,area,0,0,shown.Width,shown.Height,D.GraphicsUnit.Pixel);
            }
            if(stroke!=null&&stroke.Valid){
                g.TranslateTransform(area.X,area.Y);
                g.ScaleTransform((float)area.Width/Display.Width,(float)area.Height/Display.Height);
                stroke.Paint(g,true);
            }
        }
        g.Restore(clip);
        if(readLayer!=null){DrawReading(g,monitor);g.Restore(saved);return;}
        using var border=new D.Pen(turquoise,Math.Max(2,S(2)));
        g.DrawRectangle(border,area);
        if(!extended&&tool==CutTool.Move){
            foreach(var pt in Corners())Tile(g,new(pt.X-S(4),pt.Y-S(4),S(8),S(8)),S(1.5),turquoise);
        }
        string size=extended&&source!=null?source.Width+" × "+source.Height:area.Width+" × "+area.Height;
        if(!extended||hint=="")Label(g,size,area.X,area.Y-S(35),monitor);
        if(drag<0&&source!=null)DrawBar(g,monitor);
        if(hint!="")Label(g,hint,monitor.Left+(monitor.Width-(int)g.MeasureString(hint,uiFont).Width)/2,monitor.Top+S(17),monitor);
        g.Restore(saved);
    }
    void Label(D.Graphics g,string text,int x,int y,D.Rectangle monitor)
    {
        var z=g.MeasureString(text,smallFont);
        int width=(int)Math.Ceiling(z.Width)+S(20),height=S(27);
        var pos=new D.Rectangle(Math.Clamp(x,monitor.Left+2,Math.Max(monitor.Left+2,monitor.Right-2-width)),
            Math.Clamp(y,monitor.Top+2,Math.Max(monitor.Top+2,monitor.Bottom-2-height)),width,height);
        Tile(g,pos,S(6),D.Color.FromArgb(234,24,38,61));
        using var sf=new D.StringFormat{Alignment=D.StringAlignment.Center,LineAlignment=D.StringAlignment.Center,FormatFlags=D.StringFormatFlags.NoWrap};
        g.DrawString(text,smallFont,D.Brushes.White,pos,sf);
    }
    void DrawBar(D.Graphics g,D.Rectangle monitor)
    {
        var bar=Locate(area,monitor,scale,HasTranslation);
        for(int i=5;i>0;i--){
            var r=bar.bounds;r.Inflate(S(i),S(i));r.Offset(0,S(3));
            Tile(g,r,S(11+i),D.Color.FromArgb(10,12,31,53));
        }
        Tile(g,bar.bounds,S(11),D.Color.White);
        var lower=bar.cells[(int)BarItem.Read];
        using(var division=new D.Pen(D.Color.FromArgb(225,232,242),1))
            g.DrawLine(division,bar.bounds.X+S(10),lower.Top-S(4),bar.bounds.Right-S(10),lower.Top-S(4));
        for(int i=0;i<bar.cells.Length;i++){
            var cell=bar.cells[i];var id=(BarItem)i;
            if(i>=(int)BarItem.Read){DrawCommand(g,cell,id);continue;}
            if(i is 8 or 10 or 13 && cell.X>bar.bounds.X+S(16)){
                using var sep=new D.Pen(D.Color.FromArgb(224,231,240),S(1));
                g.DrawLine(sep,cell.X-S(3),cell.Top+S(8),cell.X-S(3),cell.Bottom-S(8));
            }
            bool active=i<=6&&(int)tool==i;
            bool enabled=Can(id);
            var bg=cell;bg.Inflate(-S(1),-S(1));
            if(id==BarItem.Accept)Tile(g,bg,S(8),hover==id?D.Color.FromArgb(0,155,127):D.Color.FromArgb(0,180,143));
            else if((hover==id&&enabled)||active)Tile(g,bg,S(7),D.Color.FromArgb(222,242,255));
            var tint=!enabled?D.Color.FromArgb(194,201,213):id==BarItem.Accept?D.Color.White:
                id==BarItem.Cancel?D.Color.FromArgb(221,67,74):active?D.Color.FromArgb(17,110,235):dark;
            var state=g.Save();
            g.TranslateTransform(cell.Left+(id==BarItem.Accept?S(17):cell.Width/2),cell.Top+cell.Height/2);g.ScaleTransform(scale,scale);
            DrawTool(g,id,tint);g.Restore(state);
            if(id==BarItem.Accept){
                using var brush=new D.SolidBrush(id==BarItem.Accept?D.Color.White:dark);
                using var center=new D.StringFormat{Alignment=D.StringAlignment.Center,LineAlignment=D.StringAlignment.Center};
                g.DrawString("完成",uiFont,brush,new D.Rectangle(cell.Left+S(27),cell.Top,cell.Width-S(33),cell.Height),center);
            }
        }
        if(hover.HasValue){
            var item=bar.cells[(int)hover.Value];
            var text=Tips[(int)hover.Value];
            int ty=item.Y-S(34);
            if(ty<monitor.Top)ty=item.Bottom+S(8);
            Label(g,text,item.Left+item.Width/2-(int)g.MeasureString(text,smallFont).Width/2-S(10),ty,monitor);
        }
    }
    void DrawCommand(D.Graphics g,D.Rectangle cell,BarItem id)
    {
        string caption=id switch{
            BarItem.Read=>"提取文字",BarItem.Translate=>HasTranslation?(compareOriginal?"看译图":"看原图"):"翻译文本",
            BarItem.Retouch=>"智能修图",BarItem.CopyTranslation=>"复制译文",BarItem.Language=>pair=="en_zh"?"转为英文":"转为中文",_=>"AI 精准翻译"};
        var bounds=cell;bounds.Inflate(-S(2),-S(1));
        var tint=id switch{BarItem.Retouch=>D.Color.FromArgb(118,72,205),BarItem.Translate=>D.Color.FromArgb(0,143,122),_=>D.Color.FromArgb(30,101,207)};
        Tile(g,bounds,S(7),hover==id?D.Color.FromArgb(34,tint):D.Color.FromArgb(12,tint));
        using var fg=new D.SolidBrush(dark);
        using var center=new D.StringFormat{LineAlignment=D.StringAlignment.Center,Alignment=D.StringAlignment.Center,FormatFlags=D.StringFormatFlags.NoWrap};
        var font=cell.Width<S(119)?smallFont:uiFont;
        if(cell.Width>=S(114)&&id!=BarItem.Precise){
            var state=g.Save();
            g.TranslateTransform(cell.Left+cell.Width/2-S(36),cell.Top+cell.Height/2);
            g.ScaleTransform(scale*.85f,scale*.85f);
            DrawTool(g,id,tint);g.Restore(state);
            cell.X+=S(12);
        }
        g.DrawString(caption,font,fg,cell,center);
    }
    void DrawTool(D.Graphics g,BarItem toolId,D.Color color)
    {
        using var p=new D.Pen(color,1.75f){StartCap=LineCap.Round,EndCap=LineCap.Round,LineJoin=LineJoin.Round};
        using var b=new D.SolidBrush(color);
        void Line(int x1,int y1,int x2,int y2)=>g.DrawLine(p,x1,y1,x2,y2);
        void Poly(params D.Point[] points)=>g.DrawLines(p,points);
        switch(toolId){
            case BarItem.Read:
                Poly(new(-8,-4),new(-8,-8),new(-4,-8));Poly(new(4,-8),new(8,-8),new(8,-4));
                Poly(new(-8,4),new(-8,8),new(-4,8));Poly(new(4,8),new(8,8),new(8,4));Line(-4,-3,4,-3);Line(0,-3,0,4);break;
            case BarItem.Translate:case BarItem.Language:
                Line(-9,-5,1,-5);Line(-4,-8,-4,-5);Poly(new(-1,-5),new(-4,1),new(-9,5));Line(-7,-2,-2,3);
                Poly(new(0,8),new(5,-3),new(10,8));Line(2,4,8,4);break;
            case BarItem.CopyTranslation:g.DrawRectangle(p,-4,-4,11,12);Poly(new(-7,4),new(-7,-8),new(3,-8));break;
            case BarItem.Precise:g.DrawEllipse(p,-8,-8,16,16);g.DrawEllipse(p,-4,-8,8,16);Line(-8,0,8,0);break;
            case BarItem.Retouch:
                Poly(new(-2,-7),new(0,-2),new(6,0),new(0,2),new(-2,8),new(-4,2),new(-9,0),new(-4,-2),new(-2,-7));
                Line(6,-9,6,-5);Line(4,-7,8,-7);break;
            case BarItem.Move:Line(-8,0,8,0);Line(0,-8,0,8);Poly(new(-3,-5),new(0,-8),new(3,-5));Poly(new(-3,5),new(0,8),new(3,5));Poly(new(5,-3),new(8,0),new(5,3));Poly(new(-5,-3),new(-8,0),new(-5,3));break;
            case BarItem.Box:g.DrawRectangle(p,-8,-6,16,12);break;
            case BarItem.Oval:g.DrawEllipse(p,-8,-7,16,14);break;
            case BarItem.Arrow:Line(-7,7,7,-7);Poly(new(-2,-7),new(7,-7),new(7,2));break;
            case BarItem.Pen:Poly(new(-8,8),new(-7,3),new(4,-8),new(8,-4),new(-3,7),new(-8,8));Line(2,-6,6,-2);break;
            case BarItem.Text:Poly(new(-7,-4),new(-7,-7),new(7,-7),new(7,-4));Line(0,-7,0,7);Line(-4,7,4,7);break;
            case BarItem.Mosaic:
                for(int y=0;y<4;y++)for(int x=0;x<4;x++)if((x+y)%2==0)g.FillRectangle(b,x*4-8,y*4-8,4,4);
                g.DrawRectangle(p,-8,-8,16,16);break;
            case BarItem.Color:using(var fill=new D.SolidBrush(ink)){g.FillEllipse(fill,-8,-8,16,16);g.DrawEllipse(p,-8,-8,16,16);}break;
            case BarItem.Undo:case BarItem.Redo:
                if(toolId==BarItem.Redo)g.ScaleTransform(-1,1);
                Poly(new(-3,-9),new(-8,-4),new(-3,1));Line(-8,-4,2,-4);g.DrawArc(p,-4,-4,12,11,-90,180);Line(2,7,-5,7);break;
            case BarItem.Long:
                Poly(new(-4,-9),new(-8,-9),new(-8,9),new(-4,9));Poly(new(4,-9),new(8,-9),new(8,9),new(4,9));
                Line(0,-6,0,6);Poly(new(-3,-3),new(0,-6),new(3,-3));Poly(new(-3,3),new(0,6),new(3,3));break;
            case BarItem.Save:Line(0,-9,0,3);Poly(new(-4,-1),new(0,3),new(4,-1));Poly(new(-8,3),new(-8,8),new(8,8),new(8,3));break;
            case BarItem.Pin:Poly(new(-5,-8),new(5,-8),new(4,-5),new(4,-1),new(7,3),new(-7,3),new(-4,-1),new(-4,-5),new(-5,-8));Line(0,3,0,9);break;
            case BarItem.Cancel:Line(-6,-6,6,6);Line(-6,6,6,-6);break;
            case BarItem.Accept:Poly(new(-7,0),new(-2,5),new(7,-5));break;
        }
    }
}
