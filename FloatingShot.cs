using D=System.Drawing;
using F=System.Windows.Forms;
using System.Drawing.Drawing2D;

namespace QingTime;
// A hollow, non-activating frame. Its pixels are physically outside the capture.
internal sealed class ScrollOutline:F.Form
{
    protected override bool ShowWithoutActivation=>true;
    protected override F.CreateParams CreateParams {
        get {var p=base.CreateParams;p.ExStyle|=0x08000000|0x00000080|0x00000020;return p;}
    }
    internal ScrollOutline(D.Rectangle target,int edge)
    {
        AutoScaleMode=F.AutoScaleMode.None;ShowInTaskbar=false;TopMost=true;
        FormBorderStyle=F.FormBorderStyle.None;StartPosition=F.FormStartPosition.Manual;
        BackColor=D.Color.FromArgb(0,190,151);
        target.Inflate(edge,edge);Bounds=target;
        var outline=new D.Region(new D.Rectangle(0,0,target.Width,target.Height));
        outline.Exclude(new D.Rectangle(edge,edge,target.Width-2*edge,target.Height-2*edge));
        Region=outline;
    }
}
internal sealed partial class RegionEditor
{
    F.Form? longBar;
    ScrollOutline? outline;
    F.Label? longStatus;
    F.Timer? clock;
    ScrollingShot? joiner;
    bool collecting;
    internal static D.Rectangle DockBar(D.Rectangle box,D.Rectangle room,int width,int height,int gap)
    {
        int x=Math.Clamp(box.X+(box.Width-width)/2,room.Left,Math.Max(room.Left,room.Right-width));
        int y=Math.Clamp(box.Top,room.Top,Math.Max(room.Top,room.Bottom-height));
        foreach(var p in new D.Point[]{new(x,box.Bottom+gap),new(x,box.Top-gap-height),new(box.Right+gap,y),new(box.Left-gap-width,y)}){
            var r=new D.Rectangle(p,new D.Size(width,height));
            if(room.Contains(r)&&!box.IntersectsWith(r))return r;
        }
        return D.Rectangle.Empty;
    }
    void StartScroll()
    {
        if(source==null||longBar!=null||extended)return;
        if(edits.Count>0){Notify("请先撤销标注，拼接长图后再标记");return;}
        if(area.Width<64||area.Height<100){Notify("请扩大选区，至少选择 64 × 100 像素");return;}
        var box=ToScreen(area);
        var room=F.Screen.FromRectangle(box).WorkingArea;
        int w=S(409),height=S(47);
        var dock=DockBar(box,room,w,height,S(9));
        bool compact=dock.IsEmpty;
        if(compact){
            w=S(156);height=S(100);
            dock=DockBar(box,room,w,height,S(8));
        }
        if(dock.IsEmpty){
            Notify("请在选区上方或下方留约 60 像素空位，供完成按钮使用");return;
        }
        joiner=new ScrollingShot(source);
        var floating=new F.Form{Text="私人定制 · 向下滚动截图",TopMost=true,ShowInTaskbar=false,AutoScaleMode=F.AutoScaleMode.None,
            FormBorderStyle=F.FormBorderStyle.None,StartPosition=F.FormStartPosition.Manual,Bounds=dock,BackColor=D.Color.White,KeyPreview=true};
        longBar=floating;
        floating.Paint+=(_,e)=>{using var p=new D.Pen(D.Color.FromArgb(137,185,225));e.Graphics.DrawRectangle(p,0,0,w-1,height-1);};
        longStatus=new F.Label{AutoSize=false,Text=compact?"在选区内向下滚动":"把鼠标移到选区内，慢慢向下滚动",ForeColor=dark,Font=smallFont,
            Bounds=new D.Rectangle(S(11),S(3),compact?w-S(20):w-S(164),compact?S(46):height-S(6)),TextAlign=D.ContentAlignment.MiddleLeft};
        floating.Controls.Add(longStatus);
        void Button(string text,int x,bool ok){
            var b=new F.Button{Text=text,Font=smallFont,FlatStyle=F.FlatStyle.Flat,Cursor=F.Cursors.Hand,
                ForeColor=ok?D.Color.White:dark,BackColor=ok?D.Color.FromArgb(18,114,235):D.Color.FromArgb(237,243,252),
                Bounds=new D.Rectangle(x,height-S(39),S(65),S(31))};
            b.FlatAppearance.BorderSize=0;b.Click+=(_,_)=>FinishScroll(ok);
            floating.Controls.Add(b);
        }
        Button("取消",w-S(145),false);Button("完成",w-S(73),true);
        floating.KeyDown+=(_,e)=>{if(e.KeyCode==F.Keys.Escape)FinishScroll(false);else if(e.KeyCode==F.Keys.Enter)FinishScroll(true);};
        floating.FormClosing+=(_,e)=>{if(longBar==floating){e.Cancel=true;floating.BeginInvoke(new Action(()=>FinishScroll(false)));}};
        Hide();outline=new ScrollOutline(box,S(2));outline.Show();
        floating.Show();floating.Bounds=dock;
        clock=new F.Timer{Interval=315};
        clock.Tick+=(_,_)=>CollectFrame();clock.Start();
    }
    void CollectFrame()
    {
        if(collecting||joiner==null||longStatus==null)return;
        collecting=true;
        try{
            using var picture=ShotPixels.Grab(ToScreen(area));
            var state=joiner.Append(picture);
            longStatus.Text=state switch{
                ScrollingShot.Result.Merged=>$"长图 {joiner.Image.Width} × {joiner.Image.Height}  ·  可继续滚动",
                ScrollingShot.Result.Unmatched=>"没有重叠，请稍向上回滚，放慢速度",
                ScrollingShot.Result.Limit=>"已达长图上限，请点击完成",
                _=>longStatus.Text};
        }catch{longStatus.Text="读取中断，可完成或取消";clock?.Stop();}
        finally{collecting=false;}
    }
    void FinishScroll(bool save)
    {
        if(longBar==null||joiner==null)return;
        clock?.Stop();
        if(save)CollectFrame();
        var output=save&&joiner.Image.Height>area.Height?(D.Bitmap)joiner.Image.Clone():null;
        EndScroll();
        if(IsDisposed)return;
        if(output!=null)LoadTall(output);
        else if(save)Notify("未发现可以拼接的滚动内容，请选中正文再试");
        Show();Bounds=screen;Activate();Invalidate();
    }
    void EndScroll()
    {
        clock?.Stop();clock?.Dispose();clock=null;
        outline?.Dispose();outline=null;
        var bar=longBar;longBar=null;longStatus=null;bar?.Close();bar?.Dispose();
        joiner?.Dispose();joiner=null;
    }
}

internal sealed class PinnedImage:F.Form
{
    readonly D.Bitmap image;
    readonly F.ContextMenuStrip menu=new();
    readonly float minZoom;
    float zoom;
    D.Point offset;
    bool moving,over;
    D.Rectangle XButton=>new(ClientSize.Width-29,4,25,25);
    internal PinnedImage(D.Bitmap owned,D.Rectangle at)
    {
        image=owned;DoubleBuffered=true;AutoScaleMode=F.AutoScaleMode.None;Text="置顶图片 · 双击关闭";
        FormBorderStyle=F.FormBorderStyle.None;StartPosition=F.FormStartPosition.Manual;
        TopMost=true;ShowInTaskbar=false;Cursor=F.Cursors.SizeAll;KeyPreview=true;
        var room=F.Screen.FromRectangle(at).WorkingArea;
        minZoom=Math.Min(1,Math.Min(60f/image.Width,60f/image.Height));
        zoom=Math.Min(1,Math.Min((float)(room.Width-6)/image.Width,(float)(room.Height-6)/image.Height));
        Bounds=new D.Rectangle(at.Location,ScaledSize());FitIn(room);
        menu.Items.Add("复制图片  Ctrl + C",null,async (_,_)=>await CopyPin());
        menu.Items.Add("另存为…",null,(_,_)=>ShotPixels.Export(image,this));
        menu.Items.Add("原始尺寸",null,(_,_)=>ResizeAround(1,new(0,0)));
        menu.Items.Add("适应屏幕",null,(_,_)=>{
            var r=F.Screen.FromControl(this).WorkingArea;
            ResizeAround(Math.Min(1,Math.Min((float)(r.Width-6)/image.Width,(float)(r.Height-6)/image.Height)),new(0,0));FitIn(r);});
        menu.Items.Add("关闭置顶  Esc",null,(_,_)=>Close());
        ContextMenuStrip=menu;
    }
    D.Size ScaledSize()=>new(Math.Max(4,(int)(image.Width*zoom)+4),Math.Max(4,(int)(image.Height*zoom)+4));
    void FitIn(D.Rectangle room)=>Location=new(Math.Clamp(Left,room.Left,Math.Max(room.Left,room.Right-Width)),Math.Clamp(Top,room.Top,Math.Max(room.Top,room.Bottom-Height)));
    void ResizeAround(float z,D.Point pivot)
    {
        float old=zoom;
        zoom=Math.Clamp(z,minZoom,Math.Min(5,31000f/Math.Max(image.Width,image.Height)));
        Bounds=new D.Rectangle(Left+(int)(pivot.X*(1-zoom/old)),Top+(int)(pivot.Y*(1-zoom/old)),ScaledSize().Width,ScaledSize().Height);
        Invalidate();
    }
    async Task CopyPin(){if(!await ShotPixels.Copy(image)&&!IsDisposed)F.MessageBox.Show(this,"剪贴板正忙，请稍后重试。");}
    protected override void OnMouseEnter(EventArgs e){base.OnMouseEnter(e);over=true;Invalidate();}
    protected override void OnMouseLeave(EventArgs e){base.OnMouseLeave(e);over=false;Invalidate();}
    protected override void OnMouseWheel(F.MouseEventArgs e){ResizeAround(zoom*(e.Delta>0?1.14f:.8772f),e.Location);}
    protected override void OnMouseDown(F.MouseEventArgs e)
    {
        if(e.Button!=F.MouseButtons.Left)return;
        if(e.Clicks>1||(Width>=48&&Height>=38&&XButton.Contains(e.Location))){Close();return;}
        offset=e.Location;moving=true;Capture=true;
    }
    protected override void OnMouseMove(F.MouseEventArgs e){if(moving&&e.Button==F.MouseButtons.Left)Location=new(F.Control.MousePosition.X-offset.X,F.Control.MousePosition.Y-offset.Y);}
    protected override void OnMouseUp(F.MouseEventArgs e){moving=Capture=false;}
    protected override void OnKeyDown(F.KeyEventArgs e){
        if(e.KeyCode==F.Keys.Escape)Close();
        if(e.Control&&e.KeyCode==F.Keys.C)_=CopyPin();
        if(e.Control&&e.KeyCode==F.Keys.S)ShotPixels.Export(image,this);
    }
    protected override void OnPaint(F.PaintEventArgs e)
    {
        var g=e.Graphics;g.Clear(D.Color.FromArgb(33,175,145));
        g.InterpolationMode=zoom>1?InterpolationMode.NearestNeighbor:InterpolationMode.HighQualityBilinear;
        g.DrawImage(image,new D.Rectangle(2,2,Width-4,Height-4),0,0,image.Width,image.Height,D.GraphicsUnit.Pixel);
        if(!over||Width<48||Height<38)return;
        using var shade=new D.SolidBrush(D.Color.FromArgb(199,21,38,62));using var p=new D.Pen(D.Color.White,2);
        g.SmoothingMode=SmoothingMode.AntiAlias;
        var r=XButton;g.FillEllipse(shade,r);g.DrawLine(p,r.X+8,r.Y+8,r.X+17,r.Y+17);g.DrawLine(p,r.X+8,r.Y+17,r.X+17,r.Y+8);
    }
    protected override void Dispose(bool disposing){if(disposing){menu.Dispose();image.Dispose();}base.Dispose(disposing);}
}
