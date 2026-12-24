using System.Threading;
using System.Net.Http;
namespace QingTime;
public sealed partial class Shell
{
    void ImportDialog(){var w=ImportWindow();w.Owner=this;w.ShowDialog();}
    internal static Window SourcePicker(IReadOnlyList<QqSource> calendars,Action<List<QqSource>> accept)
    {
        var pick=new Sheet("选择 QQ 日历","date",502);
        bool auto=calendars.Any(c=>c.Selected);
        Wrap(auto?"已勾选识别到的个人日历。请确认选择，下一步只读取所选日历中的日程。":"没有识别到个人日历，请从 QQ 邮箱返回的列表中勾选你的日历。",13).Into(pick.Form);
        var list=V();
        var checkedSources=new HashSet<QqSource>(calendars.Where(c=>c.Selected));
        var footer=Cols(0,-1,-1);
        var summary=T("",13,Muted).Into(footer);
        Btn("返回",pick.Close,"muted","",70,40).M(0,0,8).Into(footer,1);
        var next=Btn("预览所选日程",()=>{
            if(checkedSources.Count==0)return;
            accept(calendars.Where(checkedSources.Contains).ToList());
            pick.Close();
        },"main","next",148,40).Into(footer,2);
        void Update(){
            summary.Text=$"已选 {checkedSources.Count} / {calendars.Count} 个日历";
            next.IsEnabled=checkedSources.Count>0;
        }
        foreach(var c in calendars){
            var row=Cols(0,-1);
            var check=new CheckBox{
                IsChecked=c.Selected,Content=T(c.Title,14,Ink,true),VerticalContentAlignment=VerticalAlignment.Center,
                HorizontalContentAlignment=HorizontalAlignment.Stretch,Padding=new(10,0,0,0),Cursor=Cursors.Hand,
                HorizontalAlignment=HorizontalAlignment.Stretch,MinHeight=32
            }.Tip(c.Title).M(0,0,10).Into(row);
            var chip=Pill(c.Hint,c.Selected?Blue:Muted,c.Selected?"#DFEDFF":"#F0F4FA").Into(row,1);
            var card=Box(row,White,11,10,Line).M(0,0,4,7).Into(list);
            void Paint(){
                bool selected=check.IsChecked==true;
                if(selected)checkedSources.Add(c);else checkedSources.Remove(c);
                card.Background=B(selected?"#EFF6FF":White);
                card.BorderBrush=B(selected?"#A5CCFF":Line);
                Update();
            }
            check.Checked+=(_,_)=>Paint();check.Unchecked+=(_,_)=>Paint();
            chip.Cursor=Cursors.Hand;chip.MouseLeftButtonUp+=(_,_)=>check.IsChecked=check.IsChecked!=true;
            Paint();
        }
        var scroll=Scroll(list);scroll.MaxHeight=320;scroll.M(0,16,0,9).Into(pick.Form);
        Update();footer.M(0,5).Into(pick.Form);
        return pick;
    }
    internal Window ImportWindow()
    {
        var sheet=new Sheet("导入 QQ 邮箱日历","download",535);
        var form=sheet.Form;
        var modes=new Grid();var pageBox=new Grid();
        var status=Wrap("",12,Muted);
        var preview=V();
        var foot=Cols(-1,0,-1,-1);
        var address=Input(db.QQ.Address,"QQ 邮箱地址");
        var pass=new PasswordBox{Height=39,MaxLength=180}.Tip("QQ 邮箱 CalDAV 授权码");
        var auth=T("",13,Muted).M(0,0,0,7);
        void Label()=>auth.Text="日历授权码"+(db.QQ.AppliesTo(address.Text)?"（已保存，留空沿用）":"");
        address.TextChanged+=(_,_)=>Label();Label();
        var remember=new CheckBox{IsChecked=true,Content=T("记住邮箱和日历授权码",13),Padding=new(6,0,0,0),VerticalContentAlignment=VerticalAlignment.Center,Cursor=Cursors.Hand};
        var entry=V(Field("QQ 邮箱地址",address),V(auth,pass).M(0,14),remember.M(0,14),
            Box(Wrap("请在 QQ 邮箱开启 CalDAV 服务。验证成功后，勾选的账号信息将由 Windows 加密保存，取消勾选会清除已保存的账号信息。",12),Light,10,12).M(0,13));
        var local=V(IconBox("date",Blue,"#E6F1FF",48).M(0,12),
            T("选择日历文件  ·  .ics",17,Ink,true).Align().M(0,12),
            Wrap("可以多选文件。也可导入其他日历导出的 iCalendar 文件。",13).Align().M(0,9,0,15));
        bool fileMode=false,working=false;
        var cancel=new CancellationTokenSource();
        sheet.Closed+=(_,_)=>{pass.Clear();cancel.Cancel();};
        void Feedback(string message,string color=Muted){status.Text=message;status.Foreground=B(color);}
        void RenderPreview(ImportBatch batch)
        {
            modes.Visibility=pageBox.Visibility=Visibility.Collapsed;
            preview.Visibility=Visibility.Visible;
            preview.Children.Clear();foot.Children.Clear();
            var figures=Cols(0,0,0);
            void Metric(int i,string label,int count,string color)
            {
                Box(V(T(count.ToString(),25,color,true,true).Align(),T(label,12,Muted).Align().M(0,3)),Light,11,10).M(3).Into(figures,i);
            }
            Metric(0,"待导入",batch.Items.Count,Blue);Metric(1,"重复",batch.Repeat,Teal);Metric(2,"已跳过",batch.Skipped,Muted);
            figures.Into(preview);
            var incoming=batch.Items.Where(x=>x.Enabled).OrderBy(x=>x.Due).ToList();
            if(batch.Items.Count>0){
                T($"即将提醒 {incoming.Count} 项   ·   过往日程仅归档",13,Muted).M(0,17,0,9).Into(preview);
                var list=V();
                foreach(var x in incoming.Concat(batch.Items.Where(x=>!x.Enabled).OrderByDescending(x=>x.Start)).Take(80)){
                    var g=Cols(0,-1);var d=x.Enabled?x.Due:x.Start;
                    T(x.Name,13,Ink,true).Tip(x.Name).M(0,0,12).Into(g);
                    T(d.ToString("yyyy.MM.dd  ")+(x.AllDay?"全天":Fmt.Clock(d)),12,Muted).Into(g,1);
                    g.M(0,8,0,8).Into(list);Rule().Into(list);
                }
                var sc=Scroll(list);sc.MaxHeight=208;sc.Into(preview);
            }
            var details=batch.Items.Count>80?"预览前 80 条。":"";
            if(batch.Bounded>0)details+=$"{batch.Bounded} 组复杂重复规则已展开到未来 10 年或最多 25000 次。";
            if(batch.Issue!=null)details+=batch.Issue[..Math.Min(105,batch.Issue.Length)];
            if(batch.Items.Count>0)details+="全天事项在上午 09:00 提醒，其他事项在开始时提醒。";
            else details+="没有可新增的日程。";
            Feedback(details);
            Btn("返回",()=>Rebuild(),"muted","prev",80).Into(foot);
            Btn("取消",sheet.Close,"muted","",78).Into(foot,2);
            var confirm=Btn("确认导入",()=>{
                if(batch.Items.Count==0)return;
                var now=DateTime.Now;
                foreach(var p in batch.Items){ if(p.Enabled)p.Arm(now); }
                db.Plans.AddRange(batch.Items);
                if(!Save()){
                    var ids=batch.Items.Select(x=>x.Id).ToHashSet();
                    db.Plans.RemoveAll(x=>ids.Contains(x.Id));Feedback("写入失败，未导入。请检查磁盘权限和空间。",Red);return;
                }
                var next=incoming.FirstOrDefault(x=>x.Enabled);
                day=(next?.Due??batch.Items.Max(x=>x.Start)).Date;month=new(day.Year,day.Month,1);
                db.Record("日程导入",$"已导入 {batch.Items.Count} 项，重复 {batch.Repeat} 项");Save();
                sheet.Close();Navigate(1);Toast($"成功导入 {batch.Items.Count} 条日程");
            },"main","check",128,41);
            confirm.IsEnabled=batch.Items.Count>0;confirm.Into(foot,3);
        }
        async void Fetch()
        {
            if(working||simulated)return;
            var token=cancel.Token;
            try{
                working=true;modes.IsEnabled=false;pageBox.IsEnabled=false;
                foot.Children[1].IsEnabled=false;
                List<string> raw;
                if(fileMode){
                    var pick=new Microsoft.Win32.OpenFileDialog{Filter="日历文件 (*.ics)|*.ics",Multiselect=true,Title="选择日历文件"};
                    if(pick.ShowDialog(sheet)!=true)return;
                    raw=await CalendarReader.Files(pick.FileNames,token);
                }else{
                    var account=address.Text.Trim();string code=pass.Password.Trim();
                    if(code==""&&db.QQ.AppliesTo(account))code=db.QQ.Read();
                    using var qq=new QqCalendar(account,code);
                    Feedback("正在读取日历列表…",Blue);
                    var calendars=await qq.Locations(token);
                    token.ThrowIfCancellationRequested();
                    var old=db.QQ;
                    db.QQ=remember.IsChecked==true?QQOptions.For(account,code):new QQOptions();
                    if(!Save()){db.QQ=old;Feedback("账号设置保存失败，请检查磁盘空间和权限。",Red);return;}
                    pass.Clear();Label();code="";
                    List<QqSource>? selection=null;
                    var picker=SourcePicker(calendars,items=>selection=items);
                    picker.Owner=sheet;
                    Feedback("请选择要读取的日历。");
                    picker.ShowDialog();
                    token.ThrowIfCancellationRequested();
                    if(selection==null){Feedback("已返回，未读取日程。");return;}
                    var progress=new Progress<string>(s=>{if(working&&!token.IsCancellationRequested)Feedback(s,Blue);});
                    raw=await qq.Read(selection,token,progress);
                    token.ThrowIfCancellationRequested();
                }
                Feedback("正在检查日程和重复记录…",Blue);
                var existing=db.Plans.Where(x=>x.Reminder).Select(x=>x.Copy()).ToList();
                var batch=await Task.Run(()=>CalendarReader.Parse(raw,existing,DateTime.Now,token),token);
                if(!token.IsCancellationRequested)RenderPreview(batch);
            }
            catch(Exception ex){
                if(!token.IsCancellationRequested)Feedback(ex switch {
                    OperationCanceledException=>"连接超时，请稍后重试，或使用本地日历文件。",
                    HttpRequestException h=>"无法读取 QQ 日历"+(h.StatusCode==null?"":$"（{(int)h.StatusCode}）")+"。请检查网络和 CalDAV 授权。",
                    System.Security.Cryptography.CryptographicException or FormatException=>"已保存的授权码无法读取，请重新输入。",
                    ArgumentException or InvalidDataException=>ex.Message,_=>"导入失败，请检查文件格式或日历服务后再试。"
                },Red);
            }finally{working=false;modes.IsEnabled=true;pageBox.IsEnabled=true;if(foot.Children.Count>1)foot.Children[1].IsEnabled=true;}
        }
        void Rebuild()
        {
            preview.Visibility=Visibility.Collapsed;modes.Visibility=pageBox.Visibility=Visibility.Visible;
            pageBox.Children.Clear();foot.Children.Clear();
            if(fileMode){pass.Clear();local.Into(pageBox);}else entry.Into(pageBox);
            Feedback(fileMode?"先预览再导入，已有日程不会被覆盖。":"只读连接 dav.qq.com。先选择日历，再预览并确认导入。");
            Btn("取消",sheet.Close,"muted","",86,41).Into(foot,2);
            Btn(fileMode?"选择文件并预览":"读取并预览",Fetch,"main","download",158,41).Into(foot,3);
        }
        Well(Selector(new[]{"QQ 邮箱直连","本地 .ics 文件"},0,i=>{fileMode=i==1;Rebuild();})).Into(modes);
        modes.M(0,0,0,16).Into(form);pageBox.Into(form);preview.Into(form);
        status.M(0,14,0,16).Into(form);foot.Into(form);
        Rebuild();return sheet;
    }
    void ImportedSeries(Plan plan)
    {
        var dlg=new Sheet("编辑导入的系列日程","date",468){Owner=this};
        var input=Input(plan.Name,"日程名称",200);
        Field("日程内容",input).Into(dlg.Form);
        var enabled=plan.Enabled;var line=Cols(0,-1);
        T($"保留原日历的 {plan.Instances!.Count} 次日期安排",13,Muted).Into(line);
        Switch(enabled,v=>enabled=v,"启用后续提醒").Into(line,1);line.M(0,16).Into(dlg.Form);
        if(plan.Detail!=""){var sv=Scroll(Wrap(plan.Detail));sv.MaxHeight=130;sv.M(0,12).Into(dlg.Form);}
        var warning=Wrap("",12,Red).M(0,10).Into(dlg.Form);
        Btn("保存日程",()=>{
            if(string.IsNullOrWhiteSpace(input.Text)){warning.Text="请填写日程内容。";return;}
            if(enabled&&plan.Next(DateTime.Now)==default){warning.Text="该系列的提醒时间都已过去。";return;}
            plan.Name=input.Text.Trim();
            if(enabled)plan.Arm(DateTime.Now);else plan.SetDue(default,DateTime.Now);
            Save();dlg.Close();Navigate(1);
        },"main","check",120,40).Align(HorizontalAlignment.Right).M(0,10).Into(dlg.Form);
        dlg.ShowDialog();
    }
}
