using D=System.Drawing;
using F=System.Windows.Forms;
using System.Drawing.Drawing2D;
using System.Windows.Interop;

namespace QingTime;

internal enum BarItem { Move, Box, Oval, Arrow, Pen, Text, Mosaic, Color, Undo, Redo, Long, Save, Pin, Cancel, Accept, Read, Translate, Retouch, CopyTranslation, Language, Precise }
internal sealed partial class RegionEditor:F.Form
{
    readonly D.Bitmap desktop;
    readonly D.Rectangle screen;
    readonly Config settings;
    readonly Action<D.Bitmap,D.Rectangle> pin;
    readonly Action openSettings;
    readonly List<List<Mark>> edits=new();
    readonly Stack<List<Mark>> redo=new();
    EntryMode entry;
    D.Bitmap? source,preview;
    D.Bitmap? Display=>compareOriginal&&HasTranslation?beforeTranslation:preview??source;
    readonly System.Threading.CancellationTokenSource lifetime=new();
    Mark? moving;
    D.Bitmap? dragBase;
    bool reselect;

    D.Rectangle area;
    D.Point pressed,mouse;
    D.Rectangle initial;
    int drag=-1; // 0-7 are handles, 8 creates, 9 moves the crop, 10 draws, 11 moves a mark
    Mark? stroke;
    bool extended,dialog,finishing;
    CutTool tool=CutTool.Move;
    D.Color ink=D.Color.FromArgb(239,67,66);
    int thickness=4;
    readonly float scale;
    readonly D.Rectangle[] monitors;
    readonly D.Font uiFont,smallFont;
    readonly F.Timer hints=new(){Interval=3200};
    string hint="";
    BarItem? hover,buttonDown;
    internal RegionEditor(D.Bitmap shot,D.Rectangle bounds,EntryMode start,Config config,Action<D.Bitmap,D.Rectangle> keep,Action prefs,bool testing=false)
    {
        desktop=shot;screen=bounds;entry=start;settings=config;pin=keep;openSettings=prefs;
        AutoScaleMode=F.AutoScaleMode.None;FormBorderStyle=F.FormBorderStyle.None;
        StartPosition=F.FormStartPosition.Manual;ShowInTaskbar=false;TopMost=true;KeyPreview=true;
        DoubleBuffered=true;Text="私人定制 · 截图";
        SetStyle(F.ControlStyles.ResizeRedraw|F.ControlStyles.AllPaintingInWmPaint|F.ControlStyles.UserPaint,true);
        MaximumSize=D.Size.Empty;Bounds=bounds;
        monitors=testing?new[]{new D.Rectangle(D.Point.Empty,shot.Size)}:F.Screen.AllScreens.Select(s=>Local(s.Bounds)).ToArray();
        scale=testing?1:Math.Clamp(DeviceDpi/96f,1,2.3f);
        uiFont=new("Microsoft YaHei UI",14*scale,D.FontStyle.Regular,D.GraphicsUnit.Pixel);
        smallFont=new("Microsoft YaHei UI",12*scale,D.FontStyle.Regular,D.GraphicsUnit.Pixel);
        Cursor=F.Cursors.Cross;
        mouse=testing?new D.Point(20,20):F.Control.MousePosition;
        if(!testing)mouse.Offset(-bounds.X,-bounds.Y);
        hints.Tick+=(_,_)=>{hint="";hints.Stop();Invalidate();};
        Shown+=(_,_)=>{Bounds=screen;Focus();};
    }
    D.Rectangle Local(D.Rectangle r){r.Offset(-screen.Left,-screen.Top);return r;}
    D.Rectangle ToScreen(D.Rectangle r){r.Offset(screen.Location);return r;}
    D.Rectangle CurrentMonitor()
    {
        var a=area.Width==0?new D.Rectangle(mouse,new(1,1)):area;
        return monitors.OrderByDescending(m=>{var r=D.Rectangle.Intersect(a,m);return (long)r.Width*r.Height;}).First();
    }
    void Notify(string s){hint=s;hints.Stop();hints.Start();Invalidate();}
    internal void BringBack()
    {
        if(IsDisposed||dialog||finishing)return;
        if(longBar!=null){FinishScroll(true);return;}
        Activate();
    }
    protected override void Dispose(bool disposing)
    {
        if(disposing){
            lifetime.Cancel();ClearTranslation();dragBase?.Dispose();hints.Dispose();EndScroll();uiFont.Dispose();smallFont.Dispose();
            preview?.Dispose();source?.Dispose();desktop.Dispose();
        }
        base.Dispose(disposing);
    }
    void ChangeArea(D.Rectangle b,bool keep=false)
    {
        ClearTranslation();
        area=b;source?.Dispose();preview?.Dispose();source=null;preview=null;
        if(keep){
            // The underlying screen stays fixed. Masks and notes remain over their original content.
            foreach(var m in edits.Concat(redo).SelectMany(items=>items))
                m.Shift(initial.X-b.X,initial.Y-b.Y);
        }else{edits.Clear();redo.Clear();}
        extended=false;tool=CutTool.Move;stroke=null;reselect=false;
        if(area.Width>1&&area.Height>1)source=desktop.Clone(b,System.Drawing.Imaging.PixelFormat.Format32bppRgb);
        else area=D.Rectangle.Empty;
        if(keep)Rebuild();
        Invalidate();
    }
    void LoadTall(D.Bitmap tall)
    {
        ClearTranslation();source?.Dispose();preview?.Dispose();preview=null;source=tall;extended=true;
        var room=CurrentMonitor();room.Inflate(-16,-Math.Min(S(110),room.Height/4));
        area=ShotPixels.Fit(tall.Size,room);edits.Clear();redo.Clear();tool=CutTool.Move;
        Notify("长图已拼接，按原始分辨率复制或保存");
    }
    IEnumerable<Mark> VisibleMarks()=>edits.SelectMany(x=>x).GroupBy(m=>m.Id).Select(group=>group.Last());
    Mark? MovableAt(D.Point p)
    {
        if(source==null||compareOriginal||!area.Contains(p)||tool is not (CutTool.Move or CutTool.Text or CutTool.Arrow))return null;
        var q=ImagePoint(p);
        return VisibleMarks().Reverse().FirstOrDefault(m=>(tool==CutTool.Move||m.Type==tool)&&m.Hit(q,S(7)*(double)source.Width/area.Width));
    }
    void BeginMarkMove(Mark m)
    {
        moving=m;stroke=m;drag=11;
        dragBase=(D.Bitmap)source!.Clone();
        foreach(var mark in VisibleMarks())if(mark.Id!=m.Id)mark.Apply(dragBase);
    }
    void ResetMarkMove()
    {
        moving=null;stroke=null;dragBase?.Dispose();dragBase=null;
    }
    void Rebuild()
    {
        preview?.Dispose();preview=null;
        if(source!=null&&edits.Count!=0){
            preview=(D.Bitmap)source.Clone();
            foreach(var mark in VisibleMarks())mark.Apply(preview);
        }
        Invalidate();
    }
    void ApplyEdits(List<Mark> marks)
    {
        if(source==null||marks.Count==0)return;
        compareOriginal=false;
        preview??=(D.Bitmap)source.Clone();
        foreach(var m in marks)m.Apply(preview);
        edits.Add(marks);redo.Clear();Invalidate();
    }
    void Undo()
    {
        if(edits.Count==0)return;
        compareOriginal=false;redo.Push(edits[^1]);edits.RemoveAt(edits.Count-1);Rebuild();
    }
    void Redo(){if(redo.Count>0){compareOriginal=false;edits.Add(redo.Pop());Rebuild();}}
    D.Point ImagePoint(D.Point p)
    {
        var sz=source!.Size;
        return new(Math.Clamp((int)Math.Round((double)(p.X-area.X)*sz.Width/area.Width),0,sz.Width),
                   Math.Clamp((int)Math.Round((double)(p.Y-area.Y)*sz.Height/area.Height),0,sz.Height));
    }
    D.Point Limit(D.Point p)=>new(Math.Clamp(p.X,0,desktop.Width),Math.Clamp(p.Y,0,desktop.Height));
    D.Point[] Corners(){
        int l=area.Left,t=area.Top,r=area.Right,b=area.Bottom,mx=(l+r)/2,my=(t+b)/2;
        return new D.Point[]{new(l,t),new(mx,t),new(r,t),new(r,my),new(r,b),new(mx,b),new(l,b),new(l,my)};
    }
    int HandleAt(D.Point p)
    {
        if(extended||source==null||tool!=CutTool.Move)return -1;
        var corners=Corners();
        return Array.FindIndex(corners,a=>Math.Abs(a.X-p.X)<=S(7)&&Math.Abs(a.Y-p.Y)<=S(7));
    }
    static D.Rectangle Resized(D.Point p,D.Rectangle from,int index)
    {
        int l=index is 0 or 6 or 7?Math.Min(p.X,from.Right-2):from.Left;
        int t=index is 0 or 1 or 2?Math.Min(p.Y,from.Bottom-2):from.Top;
        int r=index is 2 or 3 or 4?Math.Max(p.X,from.Left+2):from.Right;
        int b=index is 4 or 5 or 6?Math.Max(p.Y,from.Top+2):from.Bottom;
        return D.Rectangle.FromLTRB(l,t,r,b);
    }
    protected override void OnMouseDown(F.MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if(dialog||finishing||longBar!=null)return;
        if(readLayer!=null){ReadDown(e);return;}
        if(e.Button==F.MouseButtons.Right){CancelAction();return;}
        if(e.Button!=F.MouseButtons.Left)return;
        mouse=pressed=Limit(e.Location);
        if(source!=null&&BarAt(mouse) is {} action){buttonDown=action;Invalidate();return;}
        if(processing)return;
        if(compareOriginal){compareOriginal=false;Invalidate();return;}
        if(e.Clicks>=2&&tool==CutTool.Move&&source!=null&&area.Contains(mouse)&&MovableAt(mouse)==null){Finish(false);return;}
        initial=area;
        if(HandleAt(mouse) is int k&&k>=0){drag=k;}
        else if(MovableAt(mouse) is {} hit){BeginMarkMove(hit);}
        else if(source==null||!area.Contains(mouse)){
            if(extended||(edits.Count>0&&tool!=CutTool.Move)){Notify("点移动工具可重新选择范围");return;}
            reselect=source!=null;drag=8;area=D.Rectangle.Empty;
        }else if(tool==CutTool.Move){
            if(extended){Notify("双击即可复制长图");return;}
            drag=9;
        }else{
            var start=ImagePoint(mouse);
            int width=Math.Max(1,(int)Math.Round(thickness*scale*source.Width/area.Width));
            stroke=new Mark(tool,start,ink,width);
            if(tool==CutTool.Text){AddText(stroke);stroke=null;return;}
            drag=10;
        }
        Capture=true;hover=null;Invalidate();
    }
    void DragTo(D.Point p)
    {
        if(drag==11&&moving!=null){
            var a=ImagePoint(pressed);var q=ImagePoint(p);
            stroke=moving.Moved(q.X-a.X,q.Y-a.Y,source!.Size);
        }
        else if(drag==10)stroke?.Extend(ImagePoint(p));
        else if(drag==9)area.Location=new(Math.Clamp(initial.X+p.X-pressed.X,0,desktop.Width-area.Width),Math.Clamp(initial.Y+p.Y-pressed.Y,0,desktop.Height-area.Height));
        else if(drag==8)area=ShotPixels.Rect(pressed,p);
        else if(drag>=0)area=Resized(p,initial,drag);
    }
    protected override void OnMouseMove(F.MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if(dialog||finishing)return;
        if(readLayer!=null){ReadMove(e);return;}
        mouse=Limit(e.Location);
        if(drag>=0){DragTo(mouse);Invalidate();return;}
        var which=source==null?null:BarAt(mouse);
        if(hover!=which||source==null){hover=which;Invalidate();}
        Cursor=which!=null?F.Cursors.Hand:HandleAt(mouse) switch{
            0 or 4=>F.Cursors.SizeNWSE,2 or 6=>F.Cursors.SizeNESW,1 or 5=>F.Cursors.SizeNS,3 or 7=>F.Cursors.SizeWE,
            _=>MovableAt(mouse)!=null||area.Contains(mouse)&&tool==CutTool.Move&&!extended?F.Cursors.SizeAll:
                tool==CutTool.Text?F.Cursors.IBeam:F.Cursors.Cross};
    }
    protected override void OnMouseUp(F.MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if(dialog||finishing||e.Button!=F.MouseButtons.Left)return;
        if(readLayer!=null){ReadUp(e);return;}
        if(buttonDown.HasValue){
            var button=buttonDown.Value;buttonDown=null;hover=null;
            if(BarAt(e.Location)==button)ExecuteItem(button,e.Location);
            if(!IsDisposed)Invalidate();
            return;
        }
        if(drag<0)return;
        DragTo(Limit(e.Location));int last=drag;drag=-1;Capture=false;
        if(last==11){
            if(stroke!=null&&moving!=null&&stroke.Start!=moving.Start){
                edits.Add(new(){stroke});redo.Clear();Rebuild();
            }
            ResetMarkMove();
        }else if(last==10){
            if(stroke is {Valid:true})ApplyEdits(new(){stroke});
            stroke=null;
        }else {
            if(last==8&&reselect&&(area.Width<2||area.Height<2)){area=initial;reselect=false;Invalidate();return;}
            if(last==8||initial!=area)ChangeArea(area,last!=8||reselect);
            if(source!=null&&entry!=EntryMode.Select){
                var type=entry;entry=EntryMode.Select;
                BeginInvoke(new Action(()=>{if(IsDisposed||source==null)return;
                    if(type==EntryMode.Long)StartScroll();else if(type==EntryMode.Read)ReadHere();else TranslateHere();}));
            }
        }
        Invalidate();
    }
    void CancelAction()
    {
        if(drag>=0){area=initial;ResetMarkMove();reselect=false;drag=-1;Capture=false;Invalidate();return;}
        if(tool!=CutTool.Move){tool=CutTool.Move;Invalidate();return;}
        if(source!=null&&!extended&&edits.Count==0){ChangeArea(D.Rectangle.Empty);return;}
        Close();
    }
    protected override void OnKeyDown(F.KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if(dialog||finishing)return;
        e.Handled=true;e.SuppressKeyPress=true;
        if(readLayer!=null){ReadKey(e);return;}
        if(e.KeyCode==F.Keys.Escape){Close();return;}
        if(drag>=0||processing)return;
        if(e.Control&&e.KeyCode==F.Keys.A){if(!extended&&edits.Count==0)ChangeArea(new(D.Point.Empty,desktop.Size));return;}
        if(Display==null)return;
        if(e.KeyCode==F.Keys.Enter||(e.Control&&e.KeyCode==F.Keys.C))Finish(false);
        else if(e.Control&&e.KeyCode==F.Keys.S)SaveImage();
        else if(e.Control&&e.KeyCode==F.Keys.Z){if(e.Shift)Redo();else Undo();}
        else if(e.Control&&e.KeyCode==F.Keys.Y)Redo();
        else if(e.KeyCode==F.Keys.P)Finish(true);
    }
    void ExecuteItem(BarItem item,D.Point p)
    {
        if(processing&&item!=BarItem.Cancel)return;
        if(!Can(item)){
            if(item==BarItem.Long)Notify(extended?"当前已是长图":"请先撤销标注，再开始滚动截图");
            return;
        }
        switch(item){
            case BarItem.Accept:Finish(false);break;
            case BarItem.Cancel:Close();break;
            case BarItem.Pin:Finish(true);break;
            case BarItem.Undo:Undo();break;
            case BarItem.Redo:Redo();break;
            case BarItem.Long:StartScroll();break;
            case BarItem.Save:SaveImage();break;
            case BarItem.Read:ReadHere();break;
            case BarItem.Translate:
                if(HasTranslation){compareOriginal=!compareOriginal;Invalidate();}
                else TranslateHere();
                break;
            case BarItem.CopyTranslation:CopyTranslation();break;
            case BarItem.Language:TranslateHere(true);break;
            case BarItem.Precise:Assistant(CloudJob.Translate,detected,true);break;
            case BarItem.Retouch:Assistant(CloudJob.Retouch);break;
            case BarItem.Color:Popup(p);break;
            default:
                var selected=(CutTool)(int)(item-BarItem.Move);
                compareOriginal=false;tool=tool==selected?CutTool.Move:selected;
                if(selected==CutTool.Move)Notify("拖动文字或箭头可移位，拖动空白处可移动选区");
                break;
        }
    }
    void Popup(D.Point p)
    {
        var menu=new F.ContextMenuStrip{Font=uiFont,ShowImageMargin=false,Padding=new F.Padding(5),AutoClose=true};
        void Add(string name,Action run,D.Color? accent=null){
            var line=menu.Items.Add(name);line.Padding=new F.Padding(10,7,12,7);
            line.ForeColor=accent??D.Color.FromArgb(28,52,88);
            line.Click+=(_,_)=>BeginInvoke(new Action(()=>{if(!IsDisposed){run();if(!IsDisposed)Invalidate();}}));
        }
        {
            foreach(var pair in new[]{("红色",0xef4342),("橙色",0xf88a17),("黄色",0xffcf00),("绿色",0x00bb85),("蓝色",0x226bff),("紫色",0x9c4de7),("白色",0xffffff),("黑色",0x172333)}){
                var c=D.Color.FromArgb(255,(pair.Item2>>16)&255,(pair.Item2>>8)&255,pair.Item2&255);
                Add((ink.ToArgb()==c.ToArgb()?"✓  ":"●  ")+pair.Item1,()=>ink=c,pair.Item2 is 0xffffff or 0xffcf00?null:c);
            }
            menu.Items.Add(new F.ToolStripSeparator());
            foreach(var item in new[]{("细线",2),("中线",4),("粗线",7)})Add((thickness==item.Item2?"✓  ":"    ")+item.Item1,()=>thickness=item.Item2);
        }
        menu.Closed+=(_,_)=>{if(IsHandleCreated)BeginInvoke(new Action(menu.Dispose));};
        menu.Show(this,p);
    }
    void SaveImage()
    {
        if(Display==null)return;
        dialog=true;
        try{ShotPixels.Export(Display,this);}finally{dialog=false;}
    }
    void ShowSheet(Window w)
    {
        dialog=true;
        try{new WindowInteropHelper(w){Owner=Handle};w.ShowDialog();}
        finally{dialog=false;if(!IsDisposed)Activate();}
    }
    void AddText(Mark m)
    {
        var dlg=new Sheet("添加文字","edit",410,true){ShowInTaskbar=false};
        var input=new TextBox{Height=92,MaxLength=800,AcceptsReturn=true,TextWrapping=TextWrapping.Wrap,VerticalContentAlignment=VerticalAlignment.Top,Padding=new(10)};
        input.Into(dlg.Form);dlg.ContentRendered+=(_,_)=>input.Focus();
        Btn("添加文字",()=>{m.Text=input.Text;dlg.Close();},"main","check",120,38).Align(HorizontalAlignment.Right).M(0,14).Into(dlg.Form);
        ShowSheet(dlg);
        if(!IsDisposed&&m.Valid){ApplyEdits(new(){m});Notify("拖动文字即可调整位置");}
    }
    void Assistant(CloudJob job,LocalReading? previous=null,bool send=false)
    {
        if(Display==null||dialog)return;
        try{
            var picture=job==CloudJob.Translate&&HasTranslation?beforeTranslation!:Display;
            var popup=new PictureAssistant(settings,picture,job,previous:previous??(HasTranslation?detected:null),direction:pair,explicitSend:send);
            ShowSheet(popup);
            if(IsDisposed)return;
            if(popup.RequestSettings){Close();openSettings();return;}
            if(popup.Copied){Close();return;}
            if(popup.Edits.Count>0){
                if(job==CloudJob.Translate){
                    var original=(D.Bitmap)picture.Clone();
                    if(HasTranslation){edits.RemoveAt(edits.Count-1);Rebuild();}
                    ClearTranslation();
                    beforeTranslation=original;translationMarks=popup.Edits;
                    detected=popup.Reading;translatedText=popup.OverlayText;
                    pair=popup.Direction;tool=CutTool.Move;
                }
                ApplyEdits(popup.Edits);
                Notify("已处理 "+popup.Edits.Count+" 处，请核对结果。Ctrl + Z 可撤销");
            }
        }catch{Notify("文字工具暂不可用，请重试");}
    }
    async void Finish(bool keep)
    {
        if(Display==null||finishing||dialog)return;
        finishing=true;
        try{
            using var snap=(D.Bitmap)Display.Clone();
            bool copied=await ShotPixels.Copy(snap);
            if(IsDisposed)return;
            if(!copied){Notify("剪贴板正忙，请重试或先保存图片");return;}
            if(keep)pin((D.Bitmap)snap.Clone(),ToScreen(area));
            Close();
        }catch{if(!IsDisposed)Notify("图片处理失败，请先保存当前图片");}
        finally{finishing=false;}
    }
}
