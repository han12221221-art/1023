using D=System.Drawing;
namespace QingTime;
internal sealed partial class RegionEditor
{
    bool processing,compareOriginal;
    D.Bitmap? beforeTranslation;
    List<Mark>? translationMarks;
    string translatedText="",pair="";
    LocalReading? detected;
    bool HasTranslation=>beforeTranslation!=null&&translationMarks!=null&&edits.Count>0&&ReferenceEquals(edits[^1],translationMarks);
    void ClearTranslation()
    {
        compareOriginal=false;translationMarks=null;detected=null;
        beforeTranslation?.Dispose();beforeTranslation=null;translatedText="";pair="";
    }
    async void CopyTranslation()
    {
        if(processing||!HasTranslation)return;
        processing=true;
        try{
            bool copied=await QuickCopy.Text(Handle,translatedText);
            if(IsDisposed)return;
            if(copied)Close();else Notify("剪贴板正忙，请再次点击复制译文");
        }finally{processing=false;}
    }
    async void TranslateHere(bool reverse=false)
    {
        if(Display==null||processing||dialog||finishing)return;
        if(!LocalLanguage.Available){
            Notify("此版本没有离线模型，可手动选择联网翻译");
            Assistant(CloudJob.Translate);return;
        }
        bool replace=reverse&&HasTranslation;
        processing=true;hover=null;
        var token=lifetime.Token;
        try{
            using var img=(D.Bitmap)(replace?beforeTranslation!:Display).Clone();
            hint="正在本机识别并原位翻译…    Esc 取消";hints.Stop();Invalidate();
            LocalReading? reading=replace?detected:null;
            reading??=await Task.Run(()=>LocalLanguage.Recognize(img,token),token);
            if(token.IsCancellationRequested)return;
            if(reading.Lines.Length==0){
                processing=false;Assistant(CloudJob.Translate);return;
            }
            string direction=replace?(pair=="en_zh"?"zh_en":"en_zh"):LocalLanguage.Pair(reading.Lines);
            var lines=reading.Lines;
            var result=await Task.Run(async ()=>{
                var targets=await LocalLanguage.Translate(direction,lines.Select(l=>l.Text).ToArray(),token);
                return (translated:targets,marks:LocalLanguage.Layout(img,lines,targets));
            },token);
            if(token.IsCancellationRequested)return;
            if(result.marks.Count==0){
                if(replace){Notify("选区中没有可反向翻译的内容");return;}
                Notify("未找到可离线翻译的中英文，请检查识别结果");
                processing=false;Assistant(CloudJob.Translate,reading);return;
            }
            if(replace){edits.RemoveAt(edits.Count-1);Rebuild();}
            ClearTranslation();
            beforeTranslation=(D.Bitmap)img.Clone();
            translationMarks=result.marks;detected=reading;pair=direction;
            translatedText=string.Join(Environment.NewLine,result.translated);
            tool=CutTool.Move;ApplyEdits(translationMarks);
            Notify((pair=="en_zh"?"英译中":"中译英")+" · 已离线处理，可查看原图或复制译文");
        }catch(Exception){
            if(!token.IsCancellationRequested)Notify("离线翻译未完成，请缩小范围或重新选择文字");
        }finally{processing=false;if(!IsDisposed)Invalidate();}
    }
}
