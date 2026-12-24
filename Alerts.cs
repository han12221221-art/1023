namespace QingTime;
internal sealed class Alarm : Sheet
{
    readonly Plan plan;
    readonly Action<Response> callback;
    readonly TextBlock countdown=T("",46,Blue,true,true);
    bool closed, interrupted;
    readonly TextBlock explanation;
    readonly TextBlock when;
    public Alarm(Plan p,bool preview,Action<Response> respond,bool guard=true,bool retry=false):base(preview?"提醒预览":"即将"+p.Job,"bell",464,true)
    {
        plan=p;callback=respond;
        Cross.Tip(preview?"关闭预览":guard?"关闭提醒，操作会触发防误关机":"关闭提醒，仍按时"+p.Job);
        var detail=H(T(p.Name,15,Ink,true).Sized(double.NaN).Tip(p.Name),Pill(preview?"模拟演示":p.Job.ToString()).M(10)).Align();
        ((TextBlock)detail.Children[0]).MaxWidth=221;
        detail.Into(Form);
        countdown.Align().M(0,4).Into(Form);
        when=T(preview?"模拟"+p.Job+"  ·  "+Fmt.Time(p.Due):$"{Fmt.Time(p.Due)}  将执行{p.Job}",14,Muted).Align().M(0,2,0,16).Into(Form);
        var btns=Cols(0,12,0);
        Btn("延时 1 小时",()=>Choose(Response.Later1),"outline","clock",double.NaN,44).Into(btns);
        Btn("延时 2 小时",()=>Choose(Response.Later2),"outline","clock",double.NaN,44).Into(btns,2);
        btns.Into(Form);
        Btn("仅取消本次计划",()=>Choose(Response.Skip),"main","",double.NaN,45,15).M(0,12).Into(Form);
        explanation=T(preview?"仅供预览，不会执行电源操作或修改计划。":guard?"检测到键鼠活动会顺延 20 分钟，仍可选择上方操作。":"点右上角 × 只关闭提醒，到点仍会"+p.Job+"。",13,preview?Teal:Muted).Align().M(0,17).Into(Form);
        if(!preview&&retry&&p.Job==Job.关机)
            Wrap("若应用阻止关机，至少 60 秒后可能强制关闭，未保存内容会丢失。",12,Red).M(0,10).Into(Form);
        Refresh(DateTime.Now);
        Closing+=(_,_)=>{if(!closed){closed=true;callback(Response.Hide);}};
    }
    public async void Automatic(DateTime target)
    {
        if(closed)return;
        interrupted=true; SheetTitle.Text=Title="已自动顺延";Cross.Tip("关闭提示"); countdown.FontFamily=Ya;countdown.FontSize=25;
        countdown.Foreground=B(Teal); countdown.Text="已退出倒计时";
        when.Text="检测到操作，已顺延至"+Fmt.Time(target);
        explanation.Text="仍可改选延时或取消。此提示将在 8 秒后关闭。";
        await Task.Delay(8000); End();
    }
    public void Refresh(DateTime now)
    {
        if(interrupted)return;
        countdown.Text=Fmt.Left(plan,now);
        if((plan.Due-now).TotalSeconds<=60)countdown.Foreground=B(Red);
    }
    public void End(){if(closed)return;closed=true;Close();}
    void Choose(Response choice){End();callback(choice);}
}

public sealed partial class Shell
{
    void PreviewAlert(Plan? source)
    {
        var sample=source?.Copy()??new Plan();
        sample.SetDue(DateTime.Now.AddSeconds(sample.Lead),DateTime.Now);
        var clock=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(250)};
        var popup=new Alarm(sample,true,answer=>{
            var text=answer switch{
                Response.Later1=>"已选择延时 1 小时",Response.Later2=>"已选择延时 2 小时",
                Response.Skip=>"已选择仅取消本次",_=>"已关闭提醒"};
            Toast("预览 · "+text+"，没有修改计划");
        });
        popup.Owner=this;popup.ShowInTaskbar=false;
        clock.Tick+=(_,_)=>{popup.Refresh(DateTime.Now);if(DateTime.Now>=sample.Due)popup.End();};
        popup.Closed+=(_,_)=>clock.Stop();clock.Start();popup.ShowDialog();
    }
    void ReminderAlert(Plan plan,string time)
    {
        if(simulated)return;
        Chime();
        var alert=new Sheet("日程提醒","date",428,true);
        Wrap(plan.Name,19,Ink).M(0,0,0,10).Into(alert.Form);
        T(time,14,Muted).Into(alert.Form);
        var actions=Cols(0,12,0);
        Btn("10 分钟后提醒",()=>{
            var p=new Plan{Job=Job.提醒,Name=plan.Name,Repeat=Pattern.仅一次,Start=DateTime.Now.AddMinutes(10)};
            p.Arm(DateTime.Now);db.Plans.Add(p);db.Record(p.Name,"10 分钟后再次提醒");Save();
            alert.Close(); if(page==1)Navigate(1);
        },"outline","clock",double.NaN,42).Into(actions);
        Btn("知道了",alert.Close,"main","check",double.NaN,42).Into(actions,2);
        actions.M(0,24).Into(alert.Form);
        alert.Show();
    }
    void FocusFinished()
    {
        var rest=pom.Rest;
        var note=rest?"休息结束":"专注完成";
        db.Record("番茄专注",note+" · "+(pom.Total/60)+" 分钟");
        Save();Chime(); if(page==2||page==3)Navigate(page);
        if(simulated)return;
        var alert=new Sheet(note,rest?"coffee":"focus",410,true);
        Wrap(rest?"休息结束，可以开始下一轮专注了。":$"本轮专注 {pom.Total/60} 分钟，今天已完成 {db.Sessions} 轮。",16,Ink).Into(alert.Form);
        var actions=Cols(0,10,0);
        Btn("稍后",alert.Close,"plain","",double.NaN,41).Into(actions);
        Btn(rest?"开始专注":"开始休息",()=>{
            alert.Close();if(!pom.Running)pom.Begin(!rest,rest?db.WorkMin:db.BreakMin,DateTime.Now);
            Restore();Navigate(2);
        },"main",rest?"focus":"coffee",double.NaN,41).Into(actions,2);
        actions.M(0,24).Into(alert.Form);alert.Show();
    }
}
