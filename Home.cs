namespace QingTime;

public sealed partial class Shell
{
    void Navigate(int index)
    {
        page=index;
        heading.Text=labels[index];
        host.Children.Clear(); live.Clear(); side.Children.Clear(); lower.Children.Clear();
        foreach(int i in new[]{ToolsPage,0,1,2,6,3,4,5})
        {
            int id=i;
            bool active=i==index;
            bool high=i<3||i==6||i==ToolsPage;
            string fg=active?White:high?"#334D73":"#526B8D";
            var b=Btn(labels[i],()=>Navigate(id),active?"main":"plain","",double.NaN,high?46:41);
            b.HorizontalContentAlignment=HorizontalAlignment.Left;
            b.Padding=new(17,0,0,0);
            b.Content=H(Ico(icons[i],high?21:19,fg).M(0,0,13),T(labels[i],high?15:14,fg,active));
            if(i==3)Box(null,"#D5E4F5").Sized(double.NaN,1).M(9,0,9,11).Into(lower);
            b.M(0,0,0,high?6:3).Into(high?side:lower);
        }
        int n=db.Plans.Count(p=>!p.Reminder);
        double wanted=index switch{0=>536+Math.Clamp(n-1,0,2)*68,1=>645,2=>570,3=>560,4=>634,6=>626,ToolsPage=>632,_=>581};
        var work=SystemParameters.WorkArea;
        double factor=Math.Min(1,Math.Min((work.Height-28)/(wanted+2),(work.Width-28)/924));
        frame.Height=wanted; Width=Math.Floor(924*factor)+28; Height=Math.Floor((wanted+2)*factor)+28;
        if(IsVisible) { Top=Math.Max(work.Top-7,Math.Min(Top,work.Bottom-Height+7)); Left=Math.Max(work.Left-7,Math.Min(Left,work.Right-Width+7)); }
        UIElement content=index switch{0=>Home(),1=>Agenda(),2=>FocusPage(),3=>History(),4=>Prefs(),6=>MemoPage(),ToolsPage=>ToolsHome(),_=>MailPage()};
        content.Into(host);
        PaintTime(DateTime.Now);
    }
    FrameworkElement Home()
    {
        var plans=db.Plans.Where(p=>!p.Reminder).ToList();
        var p=plans.FirstOrDefault(q=>q.Id==selected)??Nearest(true)??plans.FirstOrDefault();
        var root=Rows(232,60,0,65);
        var hero=new Grid();
        var card=Card(hero);
        card.Background=Grad("#FFFFFF","#DFEEFF",10);
        card.BorderBrush=B("#D4E6FF");card.Into(root);
        new Sky().Into(hero);
        var area=Cols(238,0);
        area.Into(hero);
        var dial=new Grid{Width=208,Height=208};
        var rim=new Dial(208);
        rim.Into(dial);
        var clock=T("",p?.Repeat==Pattern.倒计时?27:38,Blue,true,true).Align();
        var action=T("",13,Muted).Align().M(0,4);
        var dialBtn=Btn("",()=>EditPlan(p),"plain","",143,91);
        dialBtn.Content=V(clock,action);dialBtn.Tip("点击修改时间");
        dialBtn.Into(dial);dial.Into(area);
        var desc=V().Align(HorizontalAlignment.Left);
        desc.Into(area,1);
        var name=T(p?.Name??"设置关机时间",21,Ink,true); name.MaxWidth=209;
        bool on=p?.Enabled==true, paused=p?.Paused==true;
        var badge=Pill(on?paused?"已暂停":"进行中":p==null?"新计划":"未启用",on?paused?"#AC6804":Teal:Muted,on?paused?"#FFF4D8":"#DDF8F1":"#E6EFFA");
        H(name.Tip(name.Text),badge.M(12,1)).Into(desc);
        var detail=T("",14,"#536E92").M(0,10).Into(desc);detail.MaxWidth=312;
        var state=T("",14,Blue,true).M(0,8).Into(desc);
        var buttons=H().M(0,21).Into(desc);
        bool idle=p?.IdleLock==true;
        if(on&&p!=null){
            Btn(paused?"恢复计时":"暂停计时",()=>engine.Pause(p,DateTime.Now),"main",paused?"play":"pause",118,41).Into(buttons);
            if(idle)Btn("暂停 1 小时",PauseLocks,"outline","",112,41).M(11).Into(buttons);
            else Btn("仅取消本次",()=>engine.Change(p,Response.Skip,DateTime.Now,p.Serial),"outline","",112,41).M(11).Into(buttons);
        } else {
            Btn(p==null?"新建计划":"启用计划",()=>{ if(p==null)EditPlan(null);else Enable(p,true); },"main",p==null?"plus":"power",125,42,15).Into(buttons);
            Btn(idle?"锁屏设置":"预览提醒",()=>{if(idle)EditPlan(p);else PreviewAlert(p);},"outline","bell",115,42).M(11).Into(buttons);
        }
        live.Add(now=>{
            if(p?.IdleLock==true){
                clock.FontSize=p.IdleMinutes>9999?20:36;
                clock.Text=p.IdleMinutes.ToString();action.Text="分钟  ·  空闲锁屏";
                detail.Text=p.PauseForRemote?"检测到远程连接时暂停":"持续空闲后锁定 Windows";
                state.Text=!on?"未启用":paused?"已暂停":LockLabel(p,now);
                rim.Fraction=on?Math.Clamp(1-(p.Due-now).TotalMinutes/p.IdleMinutes,0,1):.78;
                return;
            }
            bool countdown=p?.Repeat==Pattern.倒计时;
            var tm=p==null?now.Date.AddHours(23.5):on?(paused?now.AddSeconds(p.Hold):p.Due):p.Start;
            string job=(p?.Job??Job.关机).ToString();
            clock.FontFamily=Num;
            clock.Text=countdown?(on?Fmt.Left(p!,now):p!.Clock):tm.ToString("hh:mm");
            action.Text=countdown?"倒计时":Fmt.Half(tm)+"  ·  "+job+"时间";
            rim.Fraction=on?1-Math.Clamp((p!.Paused?p.Hold:(p.Due-now).TotalSeconds)/Math.Max(1,(p.Due-p.Ready).TotalSeconds),.015,.96):.78;
            detail.Text=p==null?"点击表盘，设置你的第一个计划": (on?(p!.Changed?(p.AutoDelays>0?"已顺延 "+p.AutoDelays+" 次  ·  ":"本次 ")+Fmt.Time(tm):p.Rule+"  ·  "+(countdown?Fmt.Time(tm):p.Clock)) : p!.Rule+"  ·  "+p.Clock)+"  "+job;
            state.Text=on?(paused?"已暂停    ":"距"+job+"    ")+Fmt.Left(p!,now):p!=null?"提前 "+Fmt.Lead(p.Lead)+" 提醒":"尚未设置自动关机";
        });
        var line=Cols(-1,0,-1,-1).Into(root,0,1);
        T("我的计划",17,Ink,true).Into(line);
        Pill(plans.Count.ToString(),Blue,"#E5F0FF").Align(HorizontalAlignment.Left).M(9).Into(line,1);
        if(on&&!idle)Btn("预览提醒",()=>PreviewAlert(p),"link","bell",102,34,13).M(0,0,9).Into(line,2);
        Btn("添加计划",()=>EditPlan(null),"soft","plus",110,35).Into(line,3);
        var list=V();
        foreach(var plan in plans) PlanRow(plan,p==plan).M(0,0,0,8).Into(list);
        if(plans.Count==0)Card(T("暂无计划，添加后将在这里显示。",14,Muted).Align()).Sized(double.NaN,62).Into(list);
        Scroll(list).Into(root,0,2);
        var guard=Cols(-1,0,-1,-1);
        IconBox("guard",Teal,"#E3F8F4",35).M(0,0,12).Into(guard);
        V(T("防误关机",14,Ink,true),T("执行前 15 分钟起，有键鼠操作就顺延 20 分钟并复查",12,Muted).M(0,2)).Align(HorizontalAlignment.Left).Into(guard,1);
        Switch(db.Guard,v=>{db.Guard=v;Save();}, "也会在弹窗倒计时期间检测键鼠操作").Into(guard,2);
        var opt=Btn("提醒设置",()=>GuardDialog(p),"outline","bell",114,36,13).M(16).Into(guard,3);
        opt.Tip("调整当前计划的提醒时间");
        var footer=Box(guard,"#EDF4FF",13);footer.Padding=new(15,0,8,0);footer.M(0,5,0,0).Into(root,0,3);
        return root;
    }
    Border PlanRow(Plan p,bool chosen)
    {
        var row=Cols(42,0,118,101,34,34,62);
        var tile=Box(row,White,13,0,chosen?"#C7DDFF":Line);
        tile.Padding=new(14,0,12,0);tile.Height=63;
        var glyph=IconFor(p.Job);
        IconBox(glyph, p.Job is Job.休眠 or Job.睡眠?"#7859D8":Blue,p.Job is Job.休眠 or Job.睡眠?"#F1EBFF":"#EAF3FF",38).Into(row);
        V(T(p.Name,14,Ink,true).Tip(p.Name),T(p.Job+"  ·  "+p.Rule,12,Muted).M(0,2)).M(12,0,4).Align(HorizontalAlignment.Stretch).Into(row,1);
        var time=T(p.Clock,14,Ink,true).Into(row,2);
        var status=T(p.Enabled?p.Paused?"已暂停":"已启用":"未启用",13,p.Enabled?Teal:Muted).Into(row,3);
        if(p.Enabled)live.Add(now=>{if(!p.Paused)status.Text=p.IdleLock?LockLabel(p,now,true):Fmt.Left(p,now);if(!p.IdleLock&&p.Changed)time.Text=Fmt.Clock(p.Due);});
        Mini("edit","编辑计划",()=>EditPlan(p)).Into(row,4);
        Mini("trash","删除计划",()=>Delete(p)).Into(row,5);
        Switch(p.Enabled,v=>Enable(p,v),p.Enabled?"停用此计划":"启用此计划").M(10).Into(row,6);
        tile.MouseLeftButtonDown+=(_,e)=>{if(e.Handled)return;selected=p.Id;Navigate(0);};
        return tile;
    }
    bool CheckConflict(Plan p)
    {
        if(p.Reminder||p.IdleLock||!p.Enabled)return true;
        var other=db.Plans.FirstOrDefault(x=>x.Id!=p.Id&&!x.IdleLock&&x.Enabled&&!x.Reminder&&!x.Paused&&Math.Abs((x.Due-p.Due).TotalMinutes)<5);
        return other==null||Ask("计划时间接近",$"与“{other.Name}”的执行时间相隔不到 5 分钟。先执行的任务会阻止后一个任务。仍然保存吗？");
    }
    void Enable(Plan plan,bool enabled)
    {
        if(enabled){
            var test=plan.Copy();var now=DateTime.Now;
            if(!test.Arm(now)||test.Due<now.AddSeconds(10)){Navigate(page);EditPlan(plan);return;}
            if(!CheckConflict(test)){Navigate(page);return;}
            plan.Arm(now);selected=plan.Id;
        } else { EndAlert(plan);plan.SetDue(default,DateTime.Now); selected=Guid.Empty;}
        db.Record(plan.Name,enabled?"已启用 · "+Fmt.Time(plan.Due):"已停用");Save();Navigate(page);
    }
    void Delete(Plan p)
    {
        if(!Ask("删除"+(p.Reminder?"日程":"计划"),$"确定删除“{p.Name}”吗？"))return;
        EndAlert(p); db.Plans.Remove(p);db.Record(p.Name,"已删除");Save();Navigate(page);
    }
    void DisableAll()
    {
        if(!Ask("停用所有电源计划","这会取消当前倒计时并停用全部电源计划，保留设置。日程和番茄专注不受影响。")) return;
        if(!simulated)ShutdownObserver.Disarm();
        foreach(var p in db.Plans.Where(x=>!x.Reminder)){EndAlert(p);p.SetDue(default,DateTime.Now);}
        db.Record("电源计划","已全部停用"); Save();Navigate(page);Toast("已停用所有电源计划");
    }
    bool Ask(string title,string text) => MessageBox.Show(this,text,title,MessageBoxButton.OKCancel,MessageBoxImage.Question,MessageBoxResult.Cancel)==MessageBoxResult.OK;
}
