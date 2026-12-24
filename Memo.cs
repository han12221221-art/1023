namespace QingTime;
public sealed partial class Memo
{
    public Guid Id {get;set;}=Guid.NewGuid();
    public string Title{get;set;}="";
    public string Content{get;set;}="";
    public int Group{get;set;}=1;
    public bool Done{get;set;}
    public DateTime Updated{get;set;}=DateTime.Now;

}

public sealed partial class Shell
{
    bool board=true,showDone;
    int memoRange;
    string query="";
    static readonly string[] Category={"重要且紧急","重要不紧急","紧急不重要","不重要不紧急"};
    static readonly string[] Accent={"#D45848","#236ADD","#B4750F","#128577"};
    static readonly string[] Soft={"#FFF0EE","#E8F2FF","#FFF5DD","#E3F8F2"};
    static readonly string[] Hints={"优先处理","安排时间","尽快协调","有空再做"};
    FrameworkElement MemoPage()
    {
        var shell=Rows(51,48,0);
        var top=Cols(174,18,288,0,-1);
        Well(Selector(new[]{"四象限","列表"},board?0:1,i=>{board=i==0;Navigate(6);})).Into(top);
        Well(Selector(new[]{"全部","今日","本周","本月"},memoRange,i=>{memoRange=i;Navigate(6);})).Into(top,2);
        Btn("新建备忘",()=>EditMemo(null,1),"main","plus",118,39).Into(top,4);
        top.M(0,0,0,6).Into(shell);
        var filter=Cols(-1,213,0,-1,-1);
        H(Ico("search",16,Muted),T("搜索",13,Muted).M(6,0,10)).Into(filter);
        var search=Input(query,"搜索标题和内容",90).Sized(213,34).Into(filter,1);
        var count=T("",12,Muted).M(16).Into(filter,2);
        T("显示已完成",12,Muted).M(0,0,8).Into(filter,3);
        var box=new Grid().M(0,11).Into(shell,0,2);
        void Draw(){
            box.Children.Clear();
            var now=DateTime.Now;
            var match=db.Notes.Where(n=>string.IsNullOrWhiteSpace(query)||n.Title.Contains(query,StringComparison.CurrentCultureIgnoreCase)||
                    n.Content.Contains(query,StringComparison.CurrentCultureIgnoreCase))
                    .Select(n=>n.ForRange(memoRange,now,showDone)).OfType<MemoSlot>()
                    .OrderBy(n=>n.Done).ThenBy(n=>n.At??DateTime.MaxValue).ThenByDescending(n=>n.Note.Updated).ToList();
            count.Text=$"{match.Count(n=>!n.Done)} 待办   ·   {match.Count(n=>n.Done)} 已完成";
            var visible=match.Where(n=>!n.Done||showDone).ToList();
            if(!board){
                if(visible.Count==0){
                    Card(V(IconBox("memo",Blue,"#ECF5FF",48),T(query==""?"还没有待办备忘":"没有匹配的备忘",15,Ink,true).Align().M(0,13)).Align()).Into(box);
                } else {
                    var items=V();
                    foreach(var n in visible)MemoRow(n,false,Draw).M(0,0,0,9).Into(items);
                    Scroll(items).Into(box);
                }
                return;
            }
            var quad=Cols(0,0).Into(box); quad.RowDefinitions.Add(new());quad.RowDefinitions.Add(new());
            for(int i=0;i<4;i++) {
                int k=i;string color=Accent[k], bg=Soft[k];
                var items=visible.Where(n=>n.Note.Group==k).ToList();
                var content=Rows(-1,0);
                var header=Cols(-1,0,-1);
                H(Box(null,color,3).Sized(5,17).M(0,0,8),T(Category[k],15,Ink,true)).Into(header);
                Pill(items.Count.ToString(),color,bg).Align(HorizontalAlignment.Left).M(8).Into(header,1);
                var add=Mini("plus","添加到"+Category[k],()=>EditMemo(null,k),color,17,30);add.Background=B(bg);add.Into(header,2);
                header.M(2,0,2,8).Into(content);
                if(items.Count==0){
                    var empty=Btn("",()=>EditMemo(null,k),"plain","",double.NaN,86);
                    empty.Content=V(IconBox("memo",color,bg,33),T(query==""?Hints[k]+"  ·  点击添加":"暂无匹配项",12,Muted).Align().M(0,7));
                    empty.Into(content,0,1);
                } else {
                    var rows=V();
                    foreach(var n in items)MemoRow(n,true,Draw).M(0,0,0,5).Into(rows);
                    Scroll(rows).Into(content,0,1);
                }
                var card=Card(content,12);
                card.Background=Grad(bg,White,72);card.BorderBrush=B(bg);card.AllowDrop=true;
                card.DragOver+=(_,e)=>{e.Effects=e.Data.GetDataPresent("QingTime.Memo")?DragDropEffects.Move:DragDropEffects.None;e.Handled=true;};
                card.Drop+=(_,e)=>{
                    if(e.Data.GetData("QingTime.Memo") is not string source||!Guid.TryParse(source,out var id))return;
                    var n=db.Notes.FirstOrDefault(x=>x.Id==id);if(n==null||n.Group==k)return;
                    n.Group=k;n.Updated=DateTime.Now;Save();Draw();
                };
                card.M(k%2==1?6:0,k>1?6:0,k%2==0?6:0,k<2?6:0).Into(quad,i%2,i/2);
            }
        }
        Switch(showDone,v=>{showDone=v;Draw();},"包括已完成的备忘").Into(filter,4);
        search.TextChanged+=(_,_)=>{query=search.Text;Draw();};
        filter.Into(shell,0,1); Draw();return shell;
    }
    Border MemoRow(MemoSlot slot,bool mini,Action refresh)
    {
        var item=slot.Note;
        var row=Cols(32,0,-1,-1);
        string color=Accent[item.Group];
        var done=Mini(slot.Done?"ok":"circle",slot.Done?"恢复待办":item.Repeat==Pattern.仅一次?"标为完成":"完成本次",()=>{
            item.SetDone(slot.At,!slot.Done);Save();refresh();
        },slot.Done?Teal:"#9CACC1",18,28); done.Into(row);
        var detail=V();
        var label=T(item.Title,14,slot.Done?Muted:Ink,!slot.Done);
        if(slot.Done)label.TextDecorations=TextDecorations.Strikethrough;
        label.Into(detail);
        if(!mini&&item.Content.Length>0)T(item.Content.Replace("\r"," ").Replace("\n"," "),12,Muted).M(0,4).Into(detail);
        if(slot.At!=null||!mini){
            bool late=!slot.Done&&slot.At is {} d&&(item.AllDay?d.Date<DateTime.Today:d<DateTime.Now);
            T(slot.Caption(),12,late?Red:Muted).M(0,4).Into(detail);
        }
        detail.Background=Brushes.Transparent;detail.Cursor=Cursors.Hand;
        detail.Tip(item.Title+"\n"+slot.Caption()+(item.Content!=""?"\n"+item.Content[..Math.Min(400,item.Content.Length)]:"")+(mini?"\n点击编辑，可拖到其他象限":""));
        Point? start=null;
        detail.MouseLeftButtonDown+=(_,e)=>{start=e.GetPosition(this);detail.CaptureMouse();e.Handled=true;};
        detail.MouseMove+=(_,e)=>{
            if(!mini||start==null||e.LeftButton!=MouseButtonState.Pressed||(e.GetPosition(this)-start.Value).Length<6)return;
            start=null;detail.ReleaseMouseCapture();DragDrop.DoDragDrop(detail,new DataObject("QingTime.Memo",item.Id.ToString()),DragDropEffects.Move);
        };
        detail.MouseLeftButtonUp+=(_,_)=>{if(start==null)return;start=null;detail.ReleaseMouseCapture();EditMemo(item,item.Group);};
        detail.LostMouseCapture+=(_,_)=>start=null;
        detail.M(5,4,5,4).Align(HorizontalAlignment.Stretch).Into(row,1);
        if(!mini)Pill(Category[item.Group],color,Soft[item.Group]).M(0,0,10).Into(row,2);
        Mini("edit","编辑",()=>EditMemo(item,item.Group),Muted,15,28).Into(row,3);
        var frame=Box(row,White,10,mini?4:10,mini?"#EBF0F9":Line);
        return frame;
    }
    internal Window NoteEditor(Memo? old,int group)
    {
        var note=old?.Copy()??new Memo{Group=group,When=DateTime.Today};
        var dialog=new Sheet(old==null?"新建备忘":"编辑备忘","memo",516);
        var title=Input(note.Title,"备忘标题",100);
        var text=Input(note.Content,"备忘内容",12000);
        text.TextWrapping=TextWrapping.Wrap;text.AcceptsReturn=true;text.Height=85;
        text.Padding=new(12,10,12,10);text.VerticalScrollBarVisibility=ScrollBarVisibility.Auto;
        Field("标题",title).Into(dialog.Form);
        var date=new DatePicker{
            DisplayDateStart=new DateTime(1900,1,1),DisplayDateEnd=new DateTime(2199,12,31),SelectedDate=note.When?.Date,
            Height=39,Padding=new(7,5,3,2),FontSize=14,VerticalAlignment=VerticalAlignment.Center,Background=B(White),BorderBrush=B(Line)
        }.Tip("备忘日期");
        var dates=Cols(0,33,19,187);
        date.Into(dates);
        Mini("x","清除日期，保留为普通备忘",()=>date.SelectedDate=null,Muted,14,28).Into(dates,1);
        var setting=note.AllDay?DateTime.Now.AddMinutes(15):note.When??DateTime.Now;
        var hh=Number(Fmt.Hour12(setting.Hour),"小时");var mm=Number(setting.Minute,"分钟");
        bool pm=setting.Hour>=12,allDay=note.AllDay;
        var time=Cols(135,23,0,19,0);
        Well(Selector(new[]{"上午","下午"},pm?1:0,i=>pm=i==1)).Into(time);
        Stepper(hh,()=>12,()=>1).Into(time,2);
        T(":",21,Ink,true,true).Align().Into(time,3);
        Stepper(mm,()=>59).Into(time,4);
        var modes=new[]{Pattern.仅一次,Pattern.每周,Pattern.每月};
        var repeat=note.Repeat;
        var message=Wrap("",12,Muted);
        var cycles=V(T("重复",13,Muted).M(0,0,0,7));
        int days=note.DaysMask;
        bool pickedDays=note.Repeat==Pattern.每周;
        var weekdayRow=Cols(0,0,0,0,0,0,0);
        if(!modes.Contains(repeat))Wrap("原有重复方式为「"+repeat+"」，不重新选择则保留。",12,Teal).Into(cycles);
        Well(Selector(modes.Select(x=>x.ToString()).ToArray(),Array.IndexOf(modes,repeat),i=>{repeat=modes[i];SyncTime();})).Into(cycles);
        weekdayRow.M(0,9).Into(cycles);
        var kind=Well(Selector(new[]{"时间点","全天"},allDay?1:0,i=>{
            allDay=i==1;
            if(!date.SelectedDate.HasValue)date.SelectedDate=DateTime.Today;
            SyncTime();
        })).Into(dates,3);
        void SyncTime(){
            bool hasDate=date.SelectedDate.HasValue;
            time.Visibility=hasDate&&!allDay?Visibility.Visible:Visibility.Collapsed;
            cycles.Visibility=hasDate?Visibility.Visible:Visibility.Collapsed;
            weekdayRow.Visibility=repeat==Pattern.每周?Visibility.Visible:Visibility.Collapsed;
            message.Foreground=B(Muted);
            if(date.SelectedDate is not {} d){message.Text="未设置日期，仅在“全部”中显示。";return;}
            if(repeat==Pattern.每周){
                if(!pickedDays)days=Memo.WeekBit(d);
                weekdayRow.Children.Clear();
                for(int i=0;i<7;i++){
                    int bit=1<<i;
                    var dayButton=Btn("周"+"一二三四五六日"[i],()=>{
                        pickedDays=true;days^=bit;SyncTime();
                    },(days&bit)!=0?"main":"muted","",58,33,13);
                    dayButton.Into(weekdayRow,i);
                }
                if(days==0){message.Foreground=B(Red);message.Text="请至少选择一周中的一天。";return;}
            }
            string prefix=repeat switch{
                Pattern.每周=>Memo.WeekLabel(days)+"，",
                Pattern.每月=>$"每月 {d.Day} 日"+(d.Day>28?"，无此日期的月份跳过":"")+"，",_=>""
            };
            message.Text=prefix+(allDay?"全天显示，不弹窗。":"到点弹窗提醒。");
        }
        date.SelectedDateChanged+=(_,_)=>SyncTime();
        Field("时间",dates).M(0,11).Into(dialog.Form);
        time.M(0,10).Into(dialog.Form);
        cycles.M(0,11).Into(dialog.Form);
        message.M(0,6).Into(dialog.Form);
        SyncTime();
        Field("内容",text).M(0,10).Into(dialog.Form);
        Field("所属象限",Well(Selector(Category,note.Group,i=>note.Group=i))).M(0,13).Into(dialog.Form);
        var msg=T("",12,Red).M(0,6).Into(dialog.Form);
        var bottom=Cols(-1,0,-1,-1);
        if(old!=null)Btn("删除",()=>{
            if(MessageBox.Show(dialog,old.Repeat==Pattern.仅一次?"确认删除这条备忘吗？":"确认删除这条备忘及后续所有重复吗？","删除备忘",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
            db.Notes.Remove(old);Save();dialog.Close();Navigate(6);
        },"alert","trash",85,38).Into(bottom);
        void Commit(){
            note.Content=text.Text.Trim();
            note.Title=title.Text.Trim();
            if(note.Title==""&&note.Content!="")note.Title=note.Content.Split('\n')[0].Trim()[..Math.Min(60,note.Content.Split('\n')[0].Trim().Length)];
            if(note.Title==""){msg.Text="请填写标题或内容。";return;}
            var at=date.SelectedDate?.Date;
            if(!allDay&&at!=null){
                if(!int.TryParse(hh.Text,out int hour)||hour is <1 or >12||!int.TryParse(mm.Text,out int minute)||minute is <0 or >59){
                    msg.Text="小时请填 1 至 12，分钟请填 0 至 59。";return;
                }
                at=at.Value.AddHours(Fmt.Hour24(hour,pm)).AddMinutes(minute);
            }
            if(at!=null&&repeat==Pattern.每周&&days==0){SyncTime();return;}
            note.Schedule(at,allDay,repeat,days);
            if(old!=null&&old.When==note.When&&old.Repeat==note.Repeat&&old.AllDay==note.AllDay){
                note.CompletedDays=new(old.CompletedDays);note.LastShown=old.LastShown;note.Done=old.Done;
            }
            note.Updated=DateTime.Now;
            if(old!=null)db.Notes.Remove(old);db.Notes.Add(note);
            if(!Save()){db.Notes.Remove(note);if(old!=null)db.Notes.Add(old);msg.Text="保存失败，请检查文件权限。";return;}
            dialog.Close();query="";
            if(note.ForRange(memoRange,DateTime.Now,showDone)==null)memoRange=0;
            Navigate(6);
        }
        Btn("取消",dialog.Close,"muted","",78,39).Into(bottom,2);
        Btn("保存备忘",Commit,"main","check",120,39).M(8).Into(bottom,3);
        bottom.M(0,4).Into(dialog.Form);
        dialog.Loaded+=(_,_)=>title.Focus();
        dialog.PreviewKeyDown+=(_,e)=>{if(e.Key==Key.Enter&&Keyboard.Modifiers==ModifierKeys.Control){e.Handled=true;Commit();}};
        return dialog;
    }
    void EditMemo(Memo? item,int group)
    {
        var window=NoteEditor(item,group);window.Owner=this;window.ShowDialog();
    }
}
