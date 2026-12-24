using System.Diagnostics;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;
using Windows.Storage.Streams;
using D=System.Drawing;
namespace QingTime;

internal sealed record LineBox(string Text,D.Rectangle Bounds);
internal sealed record LocalReading(LineBox[] Lines,bool Tesseract)
{
    internal string Text=>string.Join(Environment.NewLine,Lines.Select(l=>l.Text));
}

internal static class LocalLanguage
{
    static readonly string Folder=Path.Combine(AppContext.BaseDirectory,"offline");
    static readonly string Python=Path.Combine(Folder,"python.exe");
    static readonly string Worker=Path.Combine(AppContext.BaseDirectory,"offline_worker.py");
    internal static bool Available=>File.Exists(Python)&&File.Exists(Worker);
    internal static bool PairReady(string pair)=>Available&&File.Exists(Path.Combine(Folder,"models",pair,"model","model.bin"));
    internal static string Normalize(string s)=>Regex.Replace(s.Trim(),@"(?<=[\u3400-\u9fff])\s+(?=[\u3400-\u9fff。，！？])","");
    // Isolated interpreter, fixed task names. No shell, argument text, temp pictures or model downloads.
    static async Task<string> Invoke(string mode,byte[] data,CancellationToken cancel)
    {
        if(!Available||mode is not ("read" or "en_zh" or "zh_en"))throw new InvalidOperationException("离线组件不可用");
        using var timer=CancellationTokenSource.CreateLinkedTokenSource(cancel);
        timer.CancelAfter(TimeSpan.FromSeconds(65));
        var t=timer.Token;t.ThrowIfCancellationRequested();
        var info=new ProcessStartInfo(Python){WorkingDirectory=Folder,CreateNoWindow=true,UseShellExecute=false,
            RedirectStandardInput=true,RedirectStandardOutput=true,RedirectStandardError=true,StandardOutputEncoding=Encoding.UTF8};
        foreach(var arg in new[]{"-I","-B","-X","utf8",Worker,mode})info.ArgumentList.Add(arg);
        info.Environment["OMP_THREAD_LIMIT"]="3";info.Environment["OMP_NUM_THREADS"]="3";
        using var helper=Process.Start(info)??throw new InvalidOperationException();
        using var registration=t.Register(()=>{try{if(!helper.HasExited)helper.Kill();}catch{}});
        var output=helper.StandardOutput.ReadToEndAsync(t);
        var errors=helper.StandardError.ReadToEndAsync(t);
        try{
            await helper.StandardInput.BaseStream.WriteAsync(data,t);
            helper.StandardInput.Close();
            await helper.WaitForExitAsync(t);
            string result=await output;await errors;
            if(helper.ExitCode!=0||result.Length>4_000_000)throw new InvalidDataException("离线处理未完成");
            return result;
        }finally{try{if(!helper.HasExited)helper.Kill();}catch{}}
    }
    internal static async Task<LocalReading> Recognize(D.Bitmap picture,bool preferTesseract,CancellationToken token)
    {
        foreach(bool tess in new[]{preferTesseract,!preferTesseract}){
            token.ThrowIfCancellationRequested();
            try{
                var lines=tess?await ByTesseract(picture,token):await ByWindows(picture,token);
                if(lines.Length>0)return new(lines,tess);
            }catch(Exception) when(!token.IsCancellationRequested){}
        }
        token.ThrowIfCancellationRequested();
        return new(Array.Empty<LineBox>(),false);
    }
    static void NormalizeRows(D.Bitmap image)
    {
        // Contrast-normalize each band so dark title bars and white panels can coexist.
        var data=image.LockBits(new D.Rectangle(D.Point.Empty,image.Size),System.Drawing.Imaging.ImageLockMode.ReadWrite,System.Drawing.Imaging.PixelFormat.Format32bppRgb);
        try{
            var row=new int[image.Width];var levels=new int[64];
            for(int y=0;y<image.Height;y++){
                IntPtr at=data.Scan0+data.Stride*y;
                System.Runtime.InteropServices.Marshal.Copy(at,row,0,row.Length);
                Array.Clear(levels);
                for(int x=0;x<row.Length;x++){
                    int rgb=row[x];
                    int value=(((rgb>>16)&255)*3+((rgb>>8)&255)*6+(rgb&255))/10;
                    row[x]=value;levels[value/4]++;
                }
                int background=Array.IndexOf(levels,levels.Max())*4+2;
                if(background>185)continue;
                for(int x=0;x<row.Length;x++){
                    int v=Math.Max(0,255-Math.Abs(row[x]-background)*15/10);
                    row[x]=unchecked((int)0xff000000)|(v*0x10101);
                }
                System.Runtime.InteropServices.Marshal.Copy(row,0,at,row.Length);
            }
        }finally{image.UnlockBits(data);}
    }
    internal static async Task<LineBox[]> ByTesseract(D.Bitmap photo,CancellationToken token)
    {
        if(!Available)return Array.Empty<LineBox>();
        int factor=photo.Width<=1450&&photo.Height<=1100&&photo.Height>190?2:1;
        using var copy=ShotPixels.Blank(photo.Width*factor,photo.Height*factor);
        using(var g=D.Graphics.FromImage(copy)){
            g.InterpolationMode=System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
            g.DrawImage(photo,new D.Rectangle(D.Point.Empty,copy.Size),0,0,photo.Width,photo.Height,D.GraphicsUnit.Pixel);
        }
        NormalizeRows(copy);
        using var list=JsonDocument.Parse(await Invoke("read",ShotPixels.Png(copy),token));
        var output=new List<LineBox>();
        foreach(var v in list.RootElement.EnumerateArray()){
            string text=Normalize(v[0].GetString()??"");
            var r=D.Rectangle.FromLTRB(v[1].GetInt32()/factor,v[2].GetInt32()/factor,(v[3].GetInt32()+factor-1)/factor,(v[4].GetInt32()+factor-1)/factor);
            r.Intersect(new D.Rectangle(D.Point.Empty,photo.Size));
            if(text.Length>0&&r.Width>0&&r.Height>0)output.Add(new(text,r));
        }
        return output.OrderBy(v=>v.Bounds.Top).ThenBy(v=>v.Bounds.Left).ToArray();
    }
    static async Task<LineBox[]> ByWindows(D.Bitmap photo,CancellationToken token)
    {
        var zh=OcrEngine.AvailableRecognizerLanguages.FirstOrDefault(c=>c.LanguageTag.StartsWith("zh-Hans",StringComparison.OrdinalIgnoreCase)||c.LanguageTag.Equals("zh-CN",StringComparison.OrdinalIgnoreCase));
        var ocr=(zh!=null?OcrEngine.TryCreateFromLanguage(zh):null)??OcrEngine.TryCreateFromUserProfileLanguages();
        if(ocr==null)return Array.Empty<LineBox>();
        var lines=new List<LineBox>();
        int max=Math.Min((int)OcrEngine.MaxImageDimension,4096);
        int step=max-112;
        for(int y=0;y<photo.Height;y+=step){
            token.ThrowIfCancellationRequested();
            int top=Math.Max(0,y-56),bottom=Math.Min(y+step+56,photo.Height);
            using var tile=photo.Clone(new D.Rectangle(0,top,photo.Width,bottom-top),System.Drawing.Imaging.PixelFormat.Format32bppRgb);
            using var mem=new InMemoryRandomAccessStream();
            using(var w=new DataWriter(mem)){w.WriteBytes(ShotPixels.Png(tile));await w.StoreAsync();await w.FlushAsync();w.DetachStream();}
            mem.Seek(0);var decoder=await BitmapDecoder.CreateAsync(mem);
            double scale=Math.Min(1d,(double)max/tile.Width);
            var transform=new BitmapTransform{ScaledWidth=(uint)Math.Max(1,scale*tile.Width),ScaledHeight=(uint)Math.Max(1,scale*tile.Height)};
            using var bitmap=await decoder.GetSoftwareBitmapAsync(BitmapPixelFormat.Bgra8,BitmapAlphaMode.Ignore,transform,ExifOrientationMode.IgnoreExifOrientation,ColorManagementMode.DoNotColorManage);
            var result=await ocr.RecognizeAsync(bitmap);
            foreach(var row in result.Lines){
                var words=new List<string>();D.Rectangle area=D.Rectangle.Empty;
                void Emit(){
                    var text=Normalize(string.Join(" ",words));
                    int center=area.Top+area.Height/2;
                    if(text.Length>0&&center>=y&&center<y+step&&area.Height>0&&area.Width>0)lines.Add(new(text,area));
                    area=D.Rectangle.Empty;words.Clear();
                }
                foreach(var word in row.Words){
                    var r=word.BoundingRect;
                    var box=D.Rectangle.FromLTRB((int)(r.Left/scale),top+(int)(r.Top/scale),(int)Math.Ceiling(r.Right/scale),top+(int)Math.Ceiling(r.Bottom/scale));
                    box.Intersect(new D.Rectangle(D.Point.Empty,photo.Size));
                    if(!area.IsEmpty&&box.Left-area.Right>Math.Max(12,area.Height*1.45))Emit();
                    area=area.IsEmpty?box:D.Rectangle.Union(area,box);words.Add(word.Text);
                }
                Emit();
            }
        }
        return lines.ToArray();
    }
    internal static bool Chinese(string s)=>Regex.IsMatch(s,@"[\u3400-\u9fff]");
    internal static string Pair(IEnumerable<LineBox> lines)
    {
        int han=0,latin=0;
        foreach(var l in lines){han+=l.Text.Count(c=>c is >= '\u3400' and <= '\u9fff');latin+=l.Text.Count(char.IsAsciiLetter);}
        return han>0&&han*2>latin?"zh_en":"en_zh";
    }
    static bool ShouldTranslate(string text,string pair)
    {
        if(Regex.IsMatch(text,@"(?i)^(https?://\S+|www\.\S+|\S+@\S+|[\d\W_]+|[a-z]:\\.*)$"))return false;
        return pair=="zh_en"?Chinese(text):Regex.IsMatch(text,@"[A-Za-z]{2,}");
    }
    internal static async Task<string[]> Translate(string pair,string[] rows,CancellationToken token)
    {
        var unique=rows.Where(s=>ShouldTranslate(s,pair)).Distinct(StringComparer.Ordinal).ToArray();
        if(unique.Length==0)return rows.ToArray();
        var result=await Invoke(pair,JsonSerializer.SerializeToUtf8Bytes(unique),token);
        var outputs=JsonSerializer.Deserialize<string[]>(result);
        if(outputs==null||outputs.Length!=unique.Length)throw new InvalidDataException("离线翻译不完整");
        var table=new Dictionary<string,string>(StringComparer.Ordinal);
        for(int i=0;i<unique.Length;i++)table[unique[i]]=outputs[i];
        return rows.Select(x=>table.GetValueOrDefault(x,x)).ToArray();
    }
    // Partition available space between columns. Never paint into another recognized label.
    internal static List<Mark> Layout(D.Bitmap image,LineBox[] original,string[] output)
    {
        var result=new List<Mark>();
        if(original.Length!=output.Length)return result;
        var canvas=new D.Rectangle(D.Point.Empty,image.Size);
        for(int i=0;i<original.Length;i++){
            string text=output[i].Trim();var r=original[i].Bounds;
            if(text.Length==0||text==original[i].Text||r.Width<2||r.Height<2)continue;
            int margin=Math.Max(1,Math.Min(4,r.Height/9));
            var start=D.Rectangle.Inflate(r,margin,margin);
            start.Intersect(canvas);
            if(start.Width<=1||start.Height<=1)continue;
            var bg=SampleBg(image,start);
            int right=canvas.Right;
            foreach(var other in original){
                var b=other.Bounds;
                if(b.Left>=r.Right&&b.Bottom>r.Top&&b.Top<r.Bottom)right=Math.Min(right,b.Left-2);
            }
            var space=Math.Min(right,start.Right+Math.Max(36,r.Width/2));
            int desired=(int)(text.Sum(c=>c>255?1:.54)*r.Height);
            for(int x=start.Right;x<Math.Min(space,start.Left+desired);x++){
                var pixel=image.GetPixel(x,r.Top+r.Height/2);
                if(Math.Abs(pixel.R-bg.R)+Math.Abs(pixel.G-bg.G)+Math.Abs(pixel.B-bg.B)>53)break;
                start.Width++;
            }
            var ink=bg.GetBrightness()<.51?D.Color.White:D.Color.FromArgb(23,36,56);
            var m=new Mark(CutTool.Translated,start.Location,ink,1){Text=text,Paper=bg};
            m.Extend(new(start.Right,start.Bottom));result.Add(m);
        }
        return result;
    }
    static D.Color SampleBg(D.Bitmap img,D.Rectangle r)
    {
        var pixels=new List<D.Color>();
        for(int x=r.Left;x<r.Right;x+=Math.Max(1,r.Width/36)){
            pixels.Add(img.GetPixel(x,r.Top));pixels.Add(img.GetPixel(x,r.Bottom-1));
        }
        for(int y=r.Top;y<r.Bottom;y+=Math.Max(1,r.Height/16)){
            pixels.Add(img.GetPixel(r.Left,y));pixels.Add(img.GetPixel(r.Right-1,y));
        }
        var group=pixels.GroupBy(c=>(c.R>>4,c.G>>4,c.B>>4)).OrderByDescending(g=>g.Count()).First();
        return D.Color.FromArgb((int)group.Average(c=>c.R),(int)group.Average(c=>c.G),(int)group.Average(c=>c.B));
    }
}
