using D=System.Drawing;
using F=System.Windows.Forms;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using PixelFormat=System.Drawing.Imaging.PixelFormat;
using System.Runtime.InteropServices;

namespace QingTime;
internal enum CutTool { Move, Box, Oval, Arrow, Pen, Text, Mosaic, Erase, Translated }
internal sealed class Mark
{
    internal CutTool Type;
    internal D.Point Start,End;
    internal D.Color InkColor;
    internal int Size;
    internal string Text="";
    internal Guid Id=Guid.NewGuid();
    internal D.Color Paper;
    D.Size textArea;
    D.Font TextFont()=>new("Microsoft YaHei UI",Math.Max(14,Size*4+9),D.FontStyle.Bold,D.GraphicsUnit.Pixel);
    internal void Shift(int x,int y)
    {
        Start.Offset(x,y);End.Offset(x,y);
        for(int i=0;i<Trail.Count;i++)Trail[i]=new(Trail[i].X+x,Trail[i].Y+y);
    }
    internal Mark Moved(int dx,int dy,D.Size limit)
    {
        var result=(Mark)MemberwiseClone();
        result.Trail=new(Trail);
        D.Rectangle r=Type==CutTool.Text?new(Start,textArea):Bounds;
        dx=Math.Clamp(dx,-r.Left,Math.Max(-r.Left,limit.Width-r.Right));
        dy=Math.Clamp(dy,-r.Top,Math.Max(-r.Top,limit.Height-r.Bottom));
        result.Shift(dx,dy);
        return result;
    }
    internal bool Hit(D.Point point,double tolerance)
    {
        if(Type==CutTool.Text){
            var box=new D.Rectangle(Start,textArea);box.Inflate(4,4);return box.Contains(point);
        }
        if(Type!=CutTool.Arrow)return false;
        double dx=End.X-Start.X,dy=End.Y-Start.Y;
        double d=Math.Clamp(((point.X-Start.X)*dx+(point.Y-Start.Y)*dy)/Math.Max(1,dx*dx+dy*dy),0,1);
        var x=Start.X+dx*d-point.X;var y=Start.Y+dy*d-point.Y;
        double radius=Math.Max(tolerance,Size*(d>.8?2.2:1.25));
        return x*x+y*y<=radius*radius;
    }
    internal List<D.Point> Trail=new();
    internal D.Rectangle Bounds=>ShotPixels.Rect(Start,End);
    internal Mark(CutTool type,D.Point start,D.Color color,int width)
    {
        Type=type;Start=End=start;Size=width;InkColor=color;Trail.Add(start);
    }
    internal void Extend(D.Point p)
    {
        End=p;
        if(Type==CutTool.Pen&&Trail[^1]!=p)Trail.Add(p);
    }
    internal bool Valid=>Type==CutTool.Text?Text.Length!=0:Type==CutTool.Pen?Trail.Count>0:
        Type==CutTool.Arrow?Bounds.Width+Bounds.Height>3:Bounds.Width>1&&Bounds.Height>1;

    public void Paint(D.Graphics g,bool preview=false)
    {
        var saved=g.Save();
        g.SmoothingMode=SmoothingMode.AntiAlias;
        using var brush=new D.SolidBrush(InkColor);
        using var pen=new D.Pen(brush,Size){LineJoin=LineJoin.Round,StartCap=LineCap.Round,EndCap=LineCap.Round};
        switch(Type){
            case CutTool.Box:g.DrawRectangle(pen,Bounds);break;
            case CutTool.Oval:g.DrawEllipse(pen,Bounds);break;
            case CutTool.Arrow:
                using(var head=new AdjustableArrowCap(3.6f,4.6f,true)){
                    pen.CustomEndCap=head;g.DrawLine(pen,Start,End);
                }break;
            case CutTool.Pen:
                if(Trail.Count>1)g.DrawLines(pen,Trail.ToArray());
                else g.FillEllipse(brush,Start.X-Size*.5f,Start.Y-Size*.5f,Size,Size);
                break;
            case CutTool.Text:
                using(var font=TextFont()){
                    textArea=D.Size.Ceiling(g.MeasureString(Text,font,new D.PointF(0,0),D.StringFormat.GenericTypographic));
                    g.DrawString(Text,font,brush,Start,D.StringFormat.GenericTypographic);
                }
                break;
            case CutTool.Translated:
                using(var fill=new D.SolidBrush(Paper))g.FillRectangle(fill,Bounds);
                using(var face=new D.Font("Microsoft YaHei UI",Math.Max(6,Bounds.Height*.71f),D.FontStyle.Regular,D.GraphicsUnit.Pixel))
                using(var format=new D.StringFormat(D.StringFormat.GenericTypographic){FormatFlags=D.StringFormatFlags.NoWrap,LineAlignment=D.StringAlignment.Center}){
                    var measured=g.MeasureString(Text,face,100000,format);
                    float sx=Math.Min(1,Math.Max(1,Bounds.Width-2)/Math.Max(1,measured.Width));
                    float sy=Math.Min(1,Bounds.Height/Math.Max(1,measured.Height));
                    g.SetClip(Bounds,CombineMode.Intersect);
                    g.TranslateTransform(Bounds.X+1,Bounds.Top+Bounds.Height/2f);
                    g.ScaleTransform(sx,sy);
                    g.TextRenderingHint=System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
                    g.DrawString(Text,face,brush,0,0,format);
                }
                break;
            case CutTool.Mosaic:
            case CutTool.Erase:
                if(preview){
                    using var mesh=new HatchBrush(HatchStyle.LargeCheckerBoard,D.Color.FromArgb(190,39,56,79),D.Color.FromArgb(190,234,243,255));
                    g.FillRectangle(mesh,Bounds);g.DrawRectangle(pen,Bounds);
                }
                break;
        }
        g.Restore(saved);
    }
    internal void Apply(D.Bitmap image)
    {
        var b=D.Rectangle.Intersect(new D.Rectangle(D.Point.Empty,image.Size),Bounds);
        if(Type==CutTool.Erase){ShotPixels.Repair(image,b);return;}
        if(Type==CutTool.Mosaic&&b.Width>0&&b.Height>0){
            ShotPixels.Pixelate(image,b,Math.Clamp(Size*4,8,48));return;
        }
        using var g=D.Graphics.FromImage(image);
        Paint(g);
    }
}

internal static class ShotPixels
{
    internal static D.Bitmap Blank(int w,int h)=>new(w,h,PixelFormat.Format32bppRgb);
    internal static D.Bitmap Grab(D.Rectangle area)
    {
        if(area.Width<=0||area.Height<=0||(long)area.Width*area.Height>85000000)
            throw new ArgumentOutOfRangeException(nameof(area));
        var image=Blank(area.Width,area.Height);
        try{using var g=D.Graphics.FromImage(image);
            g.CopyFromScreen(area.Location,D.Point.Empty,area.Size,D.CopyPixelOperation.SourceCopy);
            return image;
        }catch{image.Dispose();throw;}
    }
    internal static D.Rectangle Rect(D.Point a,D.Point b)=>D.Rectangle.FromLTRB(Math.Min(a.X,b.X),Math.Min(a.Y,b.Y),Math.Max(a.X,b.X),Math.Max(a.Y,b.Y));
    internal static D.Rectangle Fit(D.Size image,D.Rectangle frame,bool enlarge=false)
    {
        double f=Math.Min((double)frame.Width/image.Width,(double)frame.Height/image.Height);
        if(!enlarge)f=Math.Min(f,1);
        int w=Math.Max(1,(int)Math.Round(image.Width*f)),h=Math.Max(1,(int)Math.Round(image.Height*f));
        return new(frame.X+(frame.Width-w)/2,frame.Y+(frame.Height-h)/2,w,h);
    }
    internal static void Pixelate(D.Bitmap image,D.Rectangle b,int cell)
    {
        var lockData=image.LockBits(b,ImageLockMode.ReadWrite,PixelFormat.Format32bppRgb);
        try{
            var band=new int[b.Width*cell];var line=new int[b.Width];
            for(int top=0;top<b.Height;top+=cell){
                int h=Math.Min(cell,b.Height-top);
                for(int j=0;j<h;j++)Marshal.Copy(lockData.Scan0+(top+j)*lockData.Stride,band,j*b.Width,b.Width);
                for(int x=0;x<b.Width;x+=cell){
                    int w=Math.Min(cell,b.Width-x),n=h*w,r=0,g=0,blue=0;
                    for(int j=0;j<h;j++)for(int i=0;i<w;i++){
                        int pixel=band[j*b.Width+x+i];
                        r+=(pixel>>16)&255;g+=(pixel>>8)&255;blue+=pixel&255;
                    }
                    int avg=unchecked((int)0xff000000)|((r/n)<<16)|((g/n)<<8)|(blue/n);
                    Array.Fill(line,avg,x,w);
                }
                for(int j=0;j<h;j++)Marshal.Copy(line,0,lockData.Scan0+(top+j)*lockData.Stride,b.Width);
            }
        }finally{image.UnlockBits(lockData);}
    }
    internal static void Repair(D.Bitmap image,D.Rectangle b)
    {
        // Feather between unaffected edges, primarily for text and marks on flat backgrounds.
        if(b.Width<=0||b.Height<=0)return;
        int xl=Math.Max(0,b.Left-1),xr=Math.Min(image.Width-1,b.Right);
        int yt=Math.Max(0,b.Top-1),yb=Math.Min(image.Height-1,b.Bottom);
        var top=new D.Color[b.Width];var bottom=new D.Color[b.Width];
        for(int x=0;x<b.Width;x++){top[x]=image.GetPixel(b.X+x,yt);bottom[x]=image.GetPixel(b.X+x,yb);}
        var left=new D.Color[b.Height];var right=new D.Color[b.Height];
        for(int y=0;y<b.Height;y++){left[y]=image.GetPixel(xl,b.Y+y);right[y]=image.GetPixel(xr,b.Y+y);}
        var data=image.LockBits(b,ImageLockMode.WriteOnly,PixelFormat.Format32bppRgb);
        try{
            int[] row=new int[b.Width];
            for(int y=0;y<b.Height;y++){
                double t=b.Top==0?0:1d/(y+1),d=b.Bottom==image.Height?0:1d/(b.Height-y);
                for(int x=0;x<b.Width;x++){
                    double l=b.Left==0?0:1d/(x+1),r=b.Right==image.Width?0:1d/(b.Width-x);
                    double total=Math.Max(.000001,l+r+t+d);
                    int Mix(int a,int c,int e,int f)=>(int)Math.Round((a*l+c*r+e*t+f*d)/total);
                    var a=left[y];var c=right[y];var e=top[x];var f=bottom[x];
                    row[x]=unchecked((int)0xff000000)|(Mix(a.R,c.R,e.R,f.R)<<16)|(Mix(a.G,c.G,e.G,f.G)<<8)|Mix(a.B,c.B,e.B,f.B);
                }
                Marshal.Copy(row,0,data.Scan0+y*data.Stride,row.Length);
            }
        }finally{image.UnlockBits(data);}
    }
    internal static byte[] Png(D.Bitmap image)
    {
        using var output=new MemoryStream();image.Save(output,ImageFormat.Png);return output.ToArray();
    }
    internal static F.DataObject ClipboardPayload(D.Bitmap image,MemoryStream png)
    {
        var data=new F.DataObject();data.SetImage(image);data.SetData("PNG",false,png);
        return data;
    }
    internal static async Task<bool> Copy(D.Bitmap image)
    {
        // Persist both a native Windows bitmap and PNG for chat, Office and paint apps.
        try{
            using var png=new MemoryStream(Png(image),false);
            var data=ClipboardPayload(image,png);
            for(int i=0;i<4;i++){
                try{png.Position=0;F.Clipboard.SetDataObject(data,true,3,30);return true;}
                catch(ExternalException){await Task.Delay(75);}
            }
        }catch{}
        return false;
    }
    internal static void Export(D.Bitmap image,F.IWin32Window owner)
    {
        using var save=new F.SaveFileDialog{Filter="PNG 图片|*.png|JPEG 图片|*.jpg",FileName="截图-"+DateTime.Now.ToString("yyyyMMdd-hhmmss"),DefaultExt="png",AddExtension=true};
        if(save.ShowDialog(owner)!=F.DialogResult.OK)return;
        try{image.Save(save.FileName,save.FilterIndex==2?ImageFormat.Jpeg:ImageFormat.Png);}
        catch{F.MessageBox.Show(owner,"请选择有写入权限的目录，或换一个文件名。","保存失败");}
    }
}

// Detect vertical translations using row samples. Static edges and a narrow scroll bar
// are ignored. An ambiguous or unrelated frame is never blindly appended.
internal sealed class ScrollingShot:IDisposable
{
    const int Columns=64;
    const int MaxPixels=24_000_000;
    byte[] rows;
    readonly int w,h;
    internal D.Bitmap Image {get;private set;}
    internal enum Result{Still,Merged,Unmatched,Limit}
    internal ScrollingShot(D.Bitmap initial)
    {
        w=initial.Width;h=initial.Height;Image=(D.Bitmap)initial.Clone();
        rows=Samples(initial);
    }
    byte[] Samples(D.Bitmap image)
    {
        var result=new byte[h*Columns];var row=new int[w];
        var data=image.LockBits(new(0,0,w,h),ImageLockMode.ReadOnly,PixelFormat.Format32bppRgb);
        try{
            for(int y=0;y<h;y++){
                Marshal.Copy(data.Scan0+y*data.Stride,row,0,w);
                for(int x=0;x<Columns;x++){
                    int c=row[Math.Min(w-1,(int)((x+.5)*(w-Math.Min(13,w/12))/Columns))];
                    result[y*Columns+x]=(byte)((((c>>16)&255)*3+((c>>8)&255)*5+(c&255)*2)/10);
                }
            }
        }finally{image.UnlockBits(data);}
        return result;
    }
    internal Result Append(D.Bitmap next)
    {
        if(next.Width!=w||next.Height!=h||h<40)return Result.Unmatched;
        byte[] n=Samples(next);
        int Error(int i,int j,int step=1)
        {
            int s=0;
            for(int k=0;k<Columns;k+=step)s+=Math.Abs(rows[i*Columns+k]-n[j*Columns+k]);
            return s*step;
        }
        int first=h,last=-1,changing=0;
        for(int i=0;i<h;i++)if(Error(i,i)>Columns/2){first=Math.Min(first,i);last=i;changing++;}
        if(changing<Math.Max(3,h/120))return Result.Still;
        int top=Math.Min(first,h/5),bottom=Math.Min(h-1-last,h/5);
        int movable=h-top-bottom;
        int limit=movable-Math.Max(22,movable/6);
        double best=double.MaxValue,runner=double.MaxValue;
        int shift=0;
        for(int s=2;s<=limit;s++){
            int end=h-bottom-s;
            int step=Math.Max(1,(end-top)/80);
            int count=0,err=0,baseErr=0;
            for(int y=top;y<end;y+=step){
                int a=Error(y+s,y,2);
                int b=Error(y,y,2);
                err+=Math.Min(a,40*Columns);
                baseErr+=Math.Min(b,40*Columns);count++;
            }
            if(count==0||baseErr<Columns*count*.35||err>baseErr*.47)continue;
            double score=(double)err/(count*Columns)+.18*s/movable;
            if(score<best){if(Math.Abs(s-shift)>2)runner=best;best=score;shift=s;}
            else if(Math.Abs(s-shift)>2)runner=Math.Min(runner,score);
        }
        if(shift==0||best>5||runner-best<.009)return Result.Unmatched;
        int good=0,seen=0;
        for(int y=top;y<h-bottom-shift;y++){
            int baseline=Error(y,y);
            if(baseline<=Columns/2)continue;
            seen++;
            if(Error(y+shift,y)<Math.Max(Columns*2,baseline*.35))good++;
        }
        if(seen<2||good<seen*.64)return Result.Unmatched;
        int height=Image.Height+shift;
        if((long)height*w>MaxPixels||height>30000)return Result.Limit;
        var output=ShotPixels.Blank(w,height);
        using(var g=D.Graphics.FromImage(output)){
            int seam=Image.Height-bottom;
            g.DrawImageUnscaled(Image,0,0);
            g.SetClip(new D.Rectangle(0,seam,w,height-seam));g.DrawImageUnscaled(next,0,height-h);
        }
        rows=n;Image.Dispose();Image=output;return Result.Merged;
    }
    public void Dispose()=>Image.Dispose();
}
