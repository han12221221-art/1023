using System.Windows.Media.Imaging;

namespace QingTime;
public sealed class Brand : FrameworkElement
{
    public Brand(double size=40){Width=Height=size;}
    protected override void OnRender(DrawingContext dc)
    {
        dc.PushTransform(new ScaleTransform(ActualWidth/48,ActualHeight/48));
        dc.DrawRoundedRectangle(Grad("#48BBFF","#125AFF",60),null,new Rect(0,0,48,48),14,14);
        dc.DrawGeometry(null,new Pen(B(White),3.6){StartLineCap=PenLineCap.Round,EndLineCap=PenLineCap.Round},
            Geometry.Parse("M16.4,11.7 A14.7,14.7 0 1 0 31.6,11.7 M24,8.3 V24.3 L30.3,28.5"));
        dc.DrawEllipse(B("#83FFE4"),null,new Point(37,16),3.7,3.7);
        dc.Pop();
    }
    public static void MakeIcon(string file)
    {
        using var writer=new BinaryWriter(File.Create(file));
        int[] sizes={16,24,32,48,64,128,256};
        var blobs=new List<byte[]>();
        writer.Write((short)0);writer.Write((short)1);writer.Write((short)sizes.Length);
        int offset=6+16*sizes.Length;
        foreach(var size in sizes) {
            var logo=new Brand(size); logo.Measure(new Size(size,size));logo.Arrange(new Rect(0,0,size,size));
            var bmp=new RenderTargetBitmap(size,size,96,96,PixelFormats.Pbgra32);bmp.Render(logo);
            var enc=new PngBitmapEncoder();enc.Frames.Add(BitmapFrame.Create(bmp));
            using var ms=new MemoryStream();enc.Save(ms);var data=ms.ToArray();blobs.Add(data);
            writer.Write((byte)size);writer.Write((byte)size);writer.Write((short)0);writer.Write((short)1);writer.Write((short)32);
            writer.Write(data.Length);writer.Write(offset);offset+=data.Length;
        }
        foreach(var blob in blobs)writer.Write(blob);
    }
}
// Hand positions are measured in turns clockwise from twelve. All hands
// and the progress track sample the same instant, without counting ticks.
internal readonly record struct DialState(double Hour,double Minute,double Second,double Remaining)
{
    internal static DialState Clock(DateTime now,double remaining){
        double s=now.TimeOfDay.TotalSeconds;
        return new(s%43200/43200,s%3600/3600,s%60/60,Math.Clamp(remaining,0,1));
    }
    internal static DialState Countdown(double seconds,int total){
        double s=Math.Clamp(seconds,0,Math.Max(0,total));
        return new(0,s%3600/3600,s%60/60,total>0?s/total:0);
    }
}
internal sealed class Dial : FrameworkElement
{
    readonly bool countdown;
    readonly string accent,glow;
    readonly DrawingGroup face=new();
    readonly Pen track,hour,minute,second;
    static readonly Point center=new(112,112);
    DialState state;
    internal Func<DateTime,DialState>? Sample;
    internal Dial(double width,bool countdown=false,bool rest=false,bool animate=true)
    {
        Width=Height=width;this.countdown=countdown;
        accent=rest?"#04977F":"#2075F9";glow=rest?"#C4F1EC":"#D6E9FF";
        track=new Pen(Grad(rest?"#43D7BC":"#54B7FF",rest?"#00967D":"#135FFA",38),6.2)
            {StartLineCap=PenLineCap.Round,EndLineCap=PenLineCap.Round};
        track.Freeze();
        hour=Stroke("#173562",6.1);
        minute=Stroke(accent,countdown?4.6:4.3);
        second=Stroke("#F67950",countdown?2.1:1.65);
        BuildFace();
        if(!animate)return;
        var timer=new DispatcherTimer(DispatcherPriority.Background){Interval=TimeSpan.FromMilliseconds(40)};
        timer.Tick+=(_,_)=>{
            if(Window.GetWindow(this)?.WindowState!=WindowState.Minimized)Refresh(DateTime.Now);
        };
        void Sync(){
            if(IsLoaded&&IsVisible){Refresh(DateTime.Now);timer.Start();}
            else timer.Stop();
        }
        IsVisibleChanged+=(_,_)=>Sync();Loaded+=(_,_)=>Sync();Unloaded+=(_,_)=>timer.Stop();
    }
    internal void Refresh(DateTime now){
        if(Sample==null)return;
        var current=Sample(now);
        if(state!=current){state=current;InvalidateVisual();}
    }
    static Pen Stroke(string color,double width){
        var pen=new Pen(B(color),width){StartLineCap=PenLineCap.Round,EndLineCap=PenLineCap.Round};
        pen.Freeze();return pen;
    }
    static Point Pt(double turns,double r)=>new(112+Math.Sin(turns*Math.Tau)*r,112-Math.Cos(turns*Math.Tau)*r);
    void BuildFace()
    {
        using(var dc=face.Open()){
            var plate=new RadialGradientBrush();plate.GradientStops.Add(new(C(White),.74));
            plate.GradientStops.Add(new(C("#F0F7FF"),1));
            dc.DrawEllipse(B("#B8FFFFFF"),new Pen(B(glow),1),center,111,111);
            dc.DrawEllipse(plate,new Pen(B(glow),6),center,101,101);
            var major=Stroke(accent,2.15);var thin=Stroke("#AFCAEB",1.15);
            for(int i=0;i<60;i++){
                bool mark=i%5==0;
                dc.DrawLine(mark?major:thin,Pt(i/60d,mark?83:88),Pt(i/60d,92));
            }
            if(countdown){
                // The minute and second indicators travel outside the numeric readout.
                dc.DrawEllipse(B(White),Stroke(glow,1),center,58,58);
            }else{
                for(int i=0;i<12;i++){
                    var at=Pt(i/12d,68);
                    var label=new FormattedText((i==0?12:i).ToString(),CultureInfo.InvariantCulture,
                        FlowDirection.LeftToRight,new Typeface(Num,FontStyles.Normal,FontWeights.SemiBold,FontStretches.Normal),
                        i%3==0?16:13,B(i%3==0?Ink:"#6681A6"),VisualTreeHelper.GetDpi(this).PixelsPerDip);
                    dc.DrawText(label,new(at.X-label.Width/2,at.Y-label.Height/2));
                }
            }
        }
        face.Freeze();
    }
    protected override void OnRender(DrawingContext dc)
    {
        double scale=ActualWidth/224;
        dc.PushTransform(new ScaleTransform(scale,scale));
        dc.DrawDrawing(face);
        var left=state.Remaining;
        if(left>0){
            var end=Pt(left,101);
            if(left>=1)dc.DrawEllipse(null,track,center,101,101);
            else{
                var arc=new StreamGeometry();
                using(var c=arc.Open()){
                    c.BeginFigure(Pt(0,101),false,false);
                    c.ArcTo(end,new(101,101),0,left>.5,SweepDirection.Clockwise,true,false);
                }
                dc.DrawGeometry(null,track,arc);
            }
            dc.DrawEllipse(B(accent),new Pen(B(White),2),end,5.2,5.2);
        }
        if(countdown){
            dc.DrawLine(minute,Pt(state.Minute,60),Pt(state.Minute,79));
            dc.DrawEllipse(B(accent),null,Pt(state.Minute,60),3.6,3.6);
            dc.DrawLine(second,Pt(state.Second,62),Pt(state.Second,90));
            dc.DrawEllipse(second.Brush,null,Pt(state.Second,89),2.7,2.7);
        }else{
            dc.DrawLine(hour,Pt(state.Hour,-6),Pt(state.Hour,43));
            dc.DrawLine(minute,Pt(state.Minute,-7),Pt(state.Minute,59));
            dc.DrawLine(second,Pt(state.Second,-15),Pt(state.Second,83));
            dc.DrawEllipse(B(White),new Pen(second.Brush,2.6),center,4,4);
        }
        dc.Pop();
    }
}
// Vector landscape with translucent ridges. All drawing scales with the card.
public sealed class Sky : FrameworkElement
{
    public Sky() {IsHitTestVisible=false; ClipToBounds=true;}
    protected override void OnRender(DrawingContext d)
    {
        double w=ActualWidth,h=ActualHeight;
        if(w<1||h<1) return;
        d.PushClip(new RectangleGeometry(new Rect(0,0,w,h),16,16));
        d.PushTransform(new ScaleTransform(w/700,h/240));
        void Shape(string color,string path)=>d.DrawGeometry(B(color),null,Geometry.Parse(path));
        void Star(double x,double y,double r,string color)
        {
            d.PushTransform(new TranslateTransform(x,y));d.PushTransform(new ScaleTransform(r,r));
            Shape(color,"M0,-1 Q.08,-.08 .8,0 Q.08,.08 0,1 Q-.08,.08 -.8,0 Q-.08,-.08 0,-1");d.Pop();d.Pop();
        }
        var halo=new RadialGradientBrush(C("#AAD6E8FF"),C("#00E3F1FF"));
        d.DrawEllipse(halo,null,new Point(614,65),134,134);
        d.DrawEllipse(B("#50FFFFFF"),null,new Point(616,66),44,44);
        d.DrawEllipse(B("#49FFFFFF"),null,new Point(616,66),34,34);
        Shape("#FFFFFF","M611,39 A27,27 0 1 0 641,76 A29,29 0 0 1 611,39 Z");
        Star(637,43,7,"White"); Star(601,22,4,"White");Star(566,78,5,"#F8FCFF"); Star(665,95,6,"White");
        Star(508,43,4,"#ABCEFF");Star(547,110,4,"White");Star(678,21,3,"White");
        foreach(var pt in new[]{new Point(528,25),new Point(653,54),new Point(555,41),new Point(581,66),new Point(479,27),new Point(682,70)})
            d.DrawEllipse(B("#DFFFFFFF"),null,pt,2,2);
        Shape("#B0FFFFFF","M515,89 L567,58 519,90 Q510,94 515,89 M659,114 L690,96 661,115 Z");
        Shape("#96FFFFFF","M546,136 Q550,127 561,128 C562,109 590,104 600,125 Q619,119 626,136 Z M648,92 Q657,84 665,87 Q667,71 688,82 Q698,82 710,92 Z");
        Shape("#579CC8FF","M405,240 C490,232 518,145 583,160 C630,169 659,112 710,125 L710,244 Z");
        Shape("#66A7D4FF","M172,241 C326,223 438,248 529,189 C582,151 628,200 710,147 V245 Z");
        Shape("#7393C3FF","M407,240 Q512,211 577,190 Q660,153 712,169 V245 Z");
        Shape("#92E0F0FF","M310,240 Q467,206 521,214 Q603,225 689,185 L710,244 Z");
        void Pine(double x,double y,double k,string c)
        {
            d.PushTransform(new TranslateTransform(x,y)); d.PushTransform(new ScaleTransform(k,k));
            Shape(c,"M0,-45 L-7,-28 L-3,-29 L-11,-15 L-6,-16 L-14,-3 L-1,-5 L-1,2 L1,2 L1,-5 L14,-3 L6,-16 L11,-15 L3,-29 L7,-28 Z");d.Pop();d.Pop();
        }
        for(int i=0;i<23;i++) Pine(568+6*i,217-22*Math.Sin(.1*i),.26+.13*Math.Cos(7*i),"#86B8FB");
        Shape("#80ADDBFF","M452,242 Q580,226 617,207 Q678,177 703,191 V245 Z");
        Pine(625,215,.78,"#76A9F3"); Pine(641,212,1.18,"#70A6F4");Pine(654,213,.62,"#7CADF2");
        Pine(674,206,1.8,"#6DA2F1"); Pine(699,198,1.47,"#6AA3F3");
        Shape("#B77FAFF7","M481,244 Q552,231 589,225 Q640,223 710,193 V245 Z");
        Pine(606,232,.53,"#639BF1");Pine(619,229,.69,"#639BF1");Pine(685,222,1.31,"#4E8BE8");
        Shape("#A2669FF3","M566,244 Q671,222 710,207 V245 Z");
        d.Pop();d.Pop();
    }
}
