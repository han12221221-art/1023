using System.Windows.Media.Effects;
using System.Windows.Automation;
using System.Windows.Shapes;

namespace QingTime;
public static class Ui
{
    public const string Ink="#172C50",Muted="#627796",Blue="#176CF3",Line="#E2EBF8",Light="#F4F8FF",White="#FFFFFF",Red="#CF4654",Teal="#008C83";
    public static readonly FontFamily Ya=new("Microsoft YaHei UI");
    public static readonly FontFamily Num=new("Segoe UI Variable Display, Segoe UI");
    public static Color C(string hex)=>(Color)ColorConverter.ConvertFromString(hex);
    static readonly Dictionary<string,SolidColorBrush> colors=new();
    public static SolidColorBrush B(string hex) {
        if(!colors.TryGetValue(hex,out var b)) { b=new(C(hex));b.Freeze();colors[hex]=b; }
        return b;
    }
    public static LinearGradientBrush Grad(string from,string to,double angle=90) => new(C(from),C(to),angle);
    public static DropShadowEffect Shadow(int radius=17,int depth=4,double opacity=.09,string color="#3264A6")
        =>new(){BlurRadius=radius,ShadowDepth=depth,Direction=270,Color=C(color),Opacity=opacity,RenderingBias=RenderingBias.Quality};
    public static T M<T>(this T e,double l=0,double t=0,double r=0,double b=0) where T:FrameworkElement
    { e.Margin=new(l,t,r,b); return e; }
    public static T Sized<T>(this T e,double w,double h=double.NaN) where T:FrameworkElement {e.Width=w;e.Height=h;return e;}
    public static T Align<T>(this T e,HorizontalAlignment h=HorizontalAlignment.Center,VerticalAlignment v=VerticalAlignment.Center) where T:FrameworkElement
    {e.HorizontalAlignment=h;e.VerticalAlignment=v;return e;}
    public static T Into<T>(this T e,Panel parent,int col=0,int row=0) where T:UIElement
    {Grid.SetColumn(e,col);Grid.SetRow(e,row);parent.Children.Add(e);return e;}
    public static T Put<T>(this T e,Canvas parent,double x,double y) where T:UIElement
    {Canvas.SetLeft(e,x); Canvas.SetTop(e,y); parent.Children.Add(e); return e;}
    public static T Tip<T>(this T e,string? tip) where T:FrameworkElement
    { if(!string.IsNullOrEmpty(tip)) {e.ToolTip=tip; AutomationProperties.SetName(e,tip);ToolTipService.SetInitialShowDelay(e,320);} return e; }
    public static TextBlock T(string s,double size=14,string fg=Ink,bool bold=false,bool digits=false)
    {
        return new TextBlock{ Text=s,FontFamily=digits?Num:Ya,FontSize=size,Foreground=B(fg),
            FontWeight=bold?(digits?FontWeights.SemiBold:FontWeights.Bold):FontWeights.Normal,VerticalAlignment=VerticalAlignment.Center,
            TextTrimming=TextTrimming.CharacterEllipsis};
    }
    public static TextBlock Wrap(string s,double size=13,string fg=Muted) {
        var t=T(s,size,fg);t.TextWrapping=TextWrapping.Wrap;t.LineHeight=size+8;return t;
    }
    public static StackPanel V(params UIElement[] children){var p=new StackPanel();foreach(var e in children)p.Children.Add(e);return p;}
    public static StackPanel H(params UIElement[] children){var p=V(children); p.Orientation=Orientation.Horizontal;p.VerticalAlignment=VerticalAlignment.Center;return p;}
    static GridLength Length(double x)=> x<0?GridLength.Auto : x==0?new(1,GridUnitType.Star):new(x);
    public static Grid Cols(params double[] widths){var g=new Grid();foreach(var x in widths)g.ColumnDefinitions.Add(new(){Width=Length(x)});return g;}
    public static Grid Rows(params double[] heights){var g=new Grid();foreach(var y in heights)g.RowDefinitions.Add(new(){Height=Length(y)});return g;}
    public static Border Box(UIElement? child=null,string bg=White,double radius=14,double pad=0,string edge="Transparent")
        =>new(){Child=child,CornerRadius=new(radius),Background=B(bg),Padding=new(pad),BorderBrush=B(edge),BorderThickness=new(edge=="Transparent"?0:1)};
    public static Border Card(UIElement? child=null,double pad=0)
    {
        var b=Box(child,White,16,pad,Line);b.Effect=Shadow(14,3,.045);return b;
    }
    public static Border Pill(string text,string fg=Blue,string bg="#ECF4FF")
    { var pill=Box(T(text,12,fg),bg,8);pill.Padding=new(9,4,9,4);pill.VerticalAlignment=VerticalAlignment.Center;return pill; }
    public static Border Rule() => Box(null,Line,0).Sized(double.NaN,1);
    public static Button Btn(string text,Action on,string mode="plain",string icon="",double width=double.NaN,double height=38,double size=14)
    {
        bool primary=mode=="main";
        string fg=mode switch{"main"=>White,"alert"=>Red,"plain"=>Ink,"muted"=>Muted,_=>Blue};
        var b=new Button {Height=height,Width=width,VerticalAlignment=VerticalAlignment.Center,HorizontalContentAlignment=HorizontalAlignment.Center};
        var panel=H();
        if(icon!="") Ico(icon,size+3,fg).M(0,0,text==""?0:7).Into(panel);
        if(text!="") T(text,size,fg,mode is "main" or "soft" or "link").Into(panel);
        b.Content=panel;
        b.Padding=new(width>0?0:12,0, width>0?0:12,0);
        if(primary){ b.Background=Grad("#398FFF","#1462F5"); b.Effect=Shadow(13,4,.24,"#2373FF"); }
        else if(mode=="soft") b.Background=B("#EAF3FF");
        else if(mode=="outline"){b.Background=B(White);b.BorderBrush=B("#D0E2FF");}
        else if(mode=="alert")b.Background=B("#FFF2F3");
        if(text!="")AutomationProperties.SetName(b,text);
        b.Click+=(_,_)=>on(); return b;
    }
    public static Button Mini(string icon,string tip,Action a,string fg=Muted,int size=18,int width=32)
    {var btn=Btn("",a,"plain","",width,width);btn.Content=Ico(icon,size,fg);return btn.Tip(tip);}
    public static ToggleButton Switch(bool initial,Action<bool> change,string tip)
    {
        var b=new ToggleButton{Width=41,Height=22,IsChecked=initial,VerticalAlignment=VerticalAlignment.Center};
        b.Click+=(_,_)=>change(b.IsChecked==true);return b.Tip(tip);
    }
    public static TextBox Input(string text,string name,int limit=128)
    {var b=new TextBox{Text=text,MaxLength=limit};AutomationProperties.SetName(b,name);b.GotKeyboardFocus+=(_,_)=>b.SelectAll();return b;}
    public static StackPanel Field(string title,FrameworkElement control) => V(T(title,13,Muted).M(0,0,0,7),control);
    public static ScrollViewer Scroll(UIElement e) => new(){Content=e,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled};
    public static FrameworkElement IconBox(string key,string fg=Blue,string bg="#EDF5FF",int w=40)
       =>Box(Ico(key,w*.54,fg),bg,12).Sized(w,w).Align();
    public static FrameworkElement Ico(string key,double size=18,string color=Blue)
    {
        if(!Paths.TryGetValue(key,out var data))data=Paths["clock"];
        var p=new System.Windows.Shapes.Path{Stroke=B(color),StrokeThickness=1.85,StrokeLineJoin=PenLineJoin.Round,
            StrokeStartLineCap=PenLineCap.Round,StrokeEndLineCap=PenLineCap.Round,Data=Geometry.Parse(data)};
        var c=new Canvas{Width=24,Height=24}; c.Children.Add(p);
        return new Viewbox{Child=c,Width=size,Height=size,VerticalAlignment=VerticalAlignment.Center,HorizontalAlignment=HorizontalAlignment.Center};
    }
    public static string IconFor(Job j) => j switch { Job.关机=>"power",Job.重启=>"restart",Job.睡眠=>"moon",Job.休眠=>"moon",Job.锁屏=>"lock",Job.注销=>"exit",_=>"bell"};
    static readonly Dictionary<string,string> Paths = new(){
    ["database"]="M3,6 A9,3.5 0 1 0 21,6 A9,3.5 0 1 0 3,6 M3,6 V18 A9,3.5 0 0 0 21,18 V6 M3,12 A9,3.5 0 0 0 21,12",
    ["tools"]="M4,3 H9 Q10,3 10,4 V9 Q10,10 9,10 H4 Q3,10 3,9 V4 Q3,3 4,3 Z M17.5,2 L22,6.5 17.5,11 13,6.5 Z M4,14 H9 Q10,14 10,15 V20 Q10,21 9,21 H4 Q3,21 3,20 V15 Q3,14 4,14 Z M15,14 H20 Q21,14 21,15 V20 Q21,21 20,21 H15 Q14,21 14,20 V15 Q14,14 15,14 Z",
    ["capture"]="M3,9 V5 Q3,3 5,3 H9 M15,3 H19 Q21,3 21,5 V9 M21,15 V19 Q21,21 19,21 H15 M9,21 H5 Q3,21 3,19 V15 M12,7 V17 M7,12 H17",
    ["ocr"]="M3,8 V4 H8 M16,4 H21 V8 M21,16 V20 H16 M8,20 H3 V16 M8,8.5 H16 M12,8.5 V16 M10,16 H14",
    ["record"]="M5,4 H19 Q22,4 22,7 V17 Q22,20 19,20 H5 Q2,20 2,17 V7 Q2,4 5,4 Z M16,12 A4,4 0 1 1 8,12 A4,4 0 1 1 16,12 Z",
    ["monitor"]="M4,3 H20 Q22,3 22,5 V15 Q22,17 20,17 H4 Q2,17 2,15 V5 Q2,3 4,3 Z M8,21 H16 M12,17 V21",
    ["calc"]="M6,2 H18 Q20,2 20,4 V20 Q20,22 18,22 H6 Q4,22 4,20 V4 Q4,2 6,2 Z M8,6 H16 V9 H8 Z M8,13 H8.1 M12,13 H12.1 M16,13 V17 M8,17 H8.1 M12,17 H12.1",
    ["spark"]="M10,3 Q11.5,11 19,12.5 Q11.5,14 10,22 Q8.5,14 1,12.5 Q8.5,11 10,3 Z M18,2 V8 M15,5 H21",
    ["pin"]="M7,3 H17 L16,6 V11 L20,15 H4 L8,11 V6 Z M12,15 V22",
    ["long"]="M7,3 H4 V21 H7 M17,3 H20 V21 H17 M12,4 V20 M9,7 L12,4 15,7 M9,17 L12,20 15,17",
    ["keyboard"]="M4,5 H20 Q22,5 22,7 V17 Q22,19 20,19 H4 Q2,19 2,17 V7 Q2,5 4,5 Z M6,9 H6.1 M10,9 H10.1 M14,9 H14.1 M18,9 H18.1 M6,12 H6.1 M10,12 H10.1 M14,12 H14.1 M18,12 H18.1 M8,15 H16",
    ["translate"]="M2,5 H14 M8,2 V5 M5,8 Q7,13 12,15 M12,5 Q10,13 3,17 M12,21 L17,9 22,21 M14,17 H20",
    ["memo"]="M5,3 H18 Q20,3 20,5 V14 L13,21 H5 Q3,21 3,19 V5 Q3,3 5,3 Z M13,21 V15 Q13,14 14,14 H20 M7,8 H16 M7,12 H11",
    ["matrix"]="M3,3 H10 V10 H3 Z M14,3 H21 V10 H14 Z M3,14 H10 V21 H3 Z M14,14 H21 V21 H14 Z",
    ["search"]="M10,3 A7.5,7.5 0 1 1 9.99,3 M16,16 L21,21",
    ["clock"]="M12,2.4 A9.6,9.6 0 1 1 11.99,2.4 M12,6.5 V12 L16,14.5",
    ["power"]="M12,2 V11 M6.5,5.3 A9,9 0 1 0 17.5,5.3",
    ["restart"]="M20.6,9 A9,9 0 1 0 20.7,15 M20.6,3 V9 H15",
    ["moon"]="M20.7,14.5 A9.4,9.4 0 0 1 9.5,3 A9.6,9.6 0 1 0 20.7,14.5 Z",
    ["lock"]="M6,10 H18 Q20,10 20,12 V19 Q20,21 18,21 H6 Q4,21 4,19 V12 Q4,10 6,10 M7.5,10 V7 A4.5,4.5 0 1 1 16.5,7 V10 M12,14 V17",
    ["exit"]="M10,4 H5 Q3,4 3,6 V18 Q3,20 5,20 H10 M9,12 H21 M16,7 L21,12 16,17",
    ["date"]="M5,5 H19 Q21,5 21,7 V19 Q21,21 19,21 H5 Q3,21 3,19 V7 Q3,5 5,5 Z M7.5,2 V7 M16.5,2 V7 M3,10 H21 M7.5,14 H10 M14,14 H16.5 M7.5,17.5 H10",
    ["focus"]="M12,5.5 A8.2,8.2 0 1 1 11.99,5.5 M9,2 H15 M12,2 V5 M18,7 L20.2,4.7 M12,13.7 L15,10",
    ["mail"]="M5,4 H19 A2.3,2.3 0 0 1 21.3,6.3 V17.7 A2.3,2.3 0 0 1 19,20 H5 A2.3,2.3 0 0 1 2.7,17.7 V6.3 A2.3,2.3 0 0 1 5,4 Z M3.4,6 L12,12.8 20.6,6",
    ["log"]="M4,6 A9.3,9.3 0 1 1 2.9,14 M3.5,2.5 V8 H8.5 M12,7.5 V12 L15,14",
    ["settings"]="M10,2 H14 L14.8,4.6 L17.1,5.8 L19.7,5.2 L22,8.8 L20,11 L20,13 L22,15.2 L19.7,18.8 L17,18.2 L14.8,19.5 L14,22 H10 L9.2,19.5 L7,18.2 L4.3,18.8 L2,15.2 L4,13 L4,11 L2,8.8 L4.3,5.2 L6.9,5.8 L9.2,4.6 Z M12,8.5 A3.5,3.5 0 1 0 12.01,8.5",
    ["plus"]="M4,12 H20 M12,4 V20",["x"]="M5,5 L19,19 M5,19 L19,5",["min"]="M4,12 H20",
    ["next"]="M9,5 L16,12 9,19",["prev"]="M15,5 L8,12 15,19",
    ["edit"]="M4,16 L16.5,3.5 Q18,2 19.6,3.6 L20.5,4.5 Q22,6 20.5,7.5 L8,20 L3,21 Z M14.5,5.5 L18.5,9.5 M13,20.5 H21",
    ["trash"]="M3,6 H21 M9,5 V3 H15 V5 M5.5,6 L6.4,19 Q6.5,21 8,21 H16 Q17.5,21 17.6,19 L18.5,6 M10,10 V17 M14,10 V17",
    ["bell"]="M5,10 A7,7 0 0 1 19,10 V13 L21,17 Q21.2,18 20,18 H4 Q2.8,18 3,17 L5,13 Z M10,21 Q12,23 14,21 M12,2 V3",
    ["pause"]="M8,5 V19 M16,5 V19",["play"]="M6,4 Q6,3 7,3.5 L20,11.5 Q21,12 20,12.5 L7,20.5 Q6,21 6,20 Z",
    ["guard"]="M12,2 L21,5 V11 Q21,18 12,22 Q3,18 3,11 V5 Z M8,11.5 L11,14.5 16,9",
    ["check"]="M4,12 L9,17 20,6",["circle"]="M12,2.4 A9.6,9.6 0 1 0 12.01,2.4 Z",["ok"]="M12,2 A10,10 0 1 0 12.01,2 M7.5,12 L11,15.5 17,9.5",
    ["download"]="M12,3 V15 M6.5,10 L12,15.5 L17.5,10 M3,16 V19 Q3,21 5,21 H19 Q21,21 21,19 V16",
    ["audio"]="M3,9 V15 H7 L13,20 V4 L7,9 Z M16,9 Q19,12 16,15 M19,5.5 Q25,12 19,18.5",
    ["tray"]="M2,4 H22 V17 H2 Z M8,21 H16 M12,17 V21 M7,9 L12,13 L17,9",
    ["coffee"]="M3,9 H17 V14 Q17,21 10,21 Q3,21 3,14 Z M17,9 H19 Q22,9 22,12 Q22,15 17,15 M7,3 V5 M12,2 V5"
    };
}
