using System.Text;
namespace QingTime;
public sealed partial class Shell
{
    FrameworkElement Prefs()
    {
        var panel=V();
        var group=V();
        void Item(string icon,string title,string explanation,bool start,Action<bool> change)
        {
            var r=Cols(-1,0,-1);
            IconBox(icon,Blue,"#EEF5FF",37).M(0,0,14).Into(r);
            V(T(title,14,Ink,true),T(explanation,12,Muted).M(0,4)).Align(HorizontalAlignment.Left).Into(r,1);
            Switch(start,change,title).Into(r,2);
            r.Sized(double.NaN,70).Into(group);
        }
        Item("power","开机自动启动","登录 Windows 后在系统托盘运行。",!simulated&&Disk.AutoStart(),v=>{
            try{if(!simulated)Disk.AutoStart(v);}
            catch(Exception ex){Toast("设置失败 · "+ex.Message);Navigate(4);}
        });
        Rule().Into(group);
        Item("tray","关闭窗口时收进托盘","保持计划与日程运行。关闭此选项后，点击 × 将退出程序。",db.TrayClose,v=>{db.TrayClose=v;Save();});
        Rule().Into(group);
        Item("audio","提醒音","电源提醒、日程和专注结束时播放系统提示音。",db.Chime,v=>{db.Chime=v;Save();});

        var main=Card(group);main.Padding=new(19,5,19,5);main.Into(panel);
        CapturePrefs().M(0,13).Into(panel);
        var power=Cols(0,-1);
        V(T("电源任务",15,Ink,true),T("保留全部计划，停止自动执行。",13,Muted).M(0,5)).Into(power);
        Btn("停用所有电源计划",DisableAll,"alert","power",174,39).Into(power,1);
        Card(power,18).M(0,15).Into(panel);
        var foot=Cols(-1,0,-1);
        H(new Brand(28),T("私人定制   v1.6.0",13,Muted).M(9)).Into(foot);
        Btn("退出程序",Quit,"muted","exit",111,36,13).Into(foot,2);
        foot.M(5,17,0,0).Into(panel);
        return panel;
    }

    FrameworkElement MailPage()
    {
        var old=db.Mail;
        var stack=V();
        var head=Cols(-1,0,-1,-1);
        IconBox("mail",Blue,"#EDF5FF",42).M(0,0,13).Into(head);
        V(T("每日未关机提醒",15,Ink,true),T("到点仍开机就发一封，锁屏、顺延或取消也提醒。",12,Muted).M(0,4)).Into(head,1);
        bool pm=db.ReminderMinute>=720;
        var half=Well(Selector(new[]{"上午","下午"},pm?1:0,i=>pm=i==1)).Sized(113);
        var hh=ReminderNumber(Fmt.Hour12(db.ReminderMinute/60),true);
        var mm=ReminderNumber(db.ReminderMinute%60,false);
        H(half,hh.M(9),T(":",19,Ink,true,true).Align().M(5,0,5),mm).M(8,0,17).Into(head,2);
        var enabled=Switch(old.Enabled,_=>{},"启用每日未关机邮件").Into(head,3);
        Card(head,16).Into(stack);
        var form=V();
        var from=Input(old.Account,"发件邮箱");
        var to=Input(old.Receiver,"收件邮箱");
        var hostName=Input(old.Host,"SMTP 服务器");
        var port=Input(old.Port.ToString(),"端口",5);
        var secret=new PasswordBox{MaxLength=250}.Tip("SMTP 授权码");
        bool ssl=old.Ssl;
        var transport=Well(Selector(new[]{"SSL / TLS","STARTTLS"},ssl?0:1,i=>{
            ssl=i==0;if(port.Text=="465"||port.Text=="587")port.Text=ssl?"465":"587";
        }));
        var row=Cols(0,19,0);
        Field("发件邮箱",from).Into(row);
        Field("收件邮箱",to).Into(row,2); row.Into(form);
        var row2=Cols(0,16,80,16,230);
        Field("SMTP 服务器",hostName).Into(row2);
        Field("端口",port).Into(row2,2);
        Field("加密方式",transport).Into(row2,4);
        row2.M(0,15).Into(form);
        var label=T("邮箱授权码"+(old.Secret!=""?"（已保存，留空沿用）":""),13,Muted).M(0,0,0,7);
        V(label,secret).M(0,15).Into(form);
        var report=Wrap("授权码由 Windows 加密保存在本机。测试会向上方收件邮箱发送一封邮件。",12,Muted);
        void Print(string s,bool fail=false){report.Text=s;report.Foreground=B(fail?Red:Teal);}
        report.MaxHeight=44; report.M(0,11).Into(form);
        MailOptions Read(bool validate){
            int.TryParse(port.Text,out var n);
            var mail=new MailOptions{Enabled=enabled.IsChecked==true,Host=hostName.Text.Trim(),Port=n,Ssl=ssl,
                 Account=from.Text.Trim(),Receiver=to.Text.Trim(),Secret=db.Mail.Secret};
            if(secret.Password.Length>0)mail.SetSecret(secret.Password);
            else if(!string.Equals(mail.Account,db.Mail.Account,StringComparison.OrdinalIgnoreCase)
                    ||!string.Equals(mail.Host,db.Mail.Host,StringComparison.OrdinalIgnoreCase)||mail.Port!=db.Mail.Port||mail.Ssl!=db.Mail.Ssl)
                mail.Secret="";
            if(validate||mail.Enabled)mail.Check();
            return mail;
        }
        var buttons=Cols(0,-1,-1);
        Button? test=null;
        test=Btn("发送测试邮件",async ()=>{
            if(simulated)return;
            test!.IsEnabled=false;
            try{
                var m=Read(true);Print("正在连接邮箱服务器…");
                await m.Send("测试邮件","测试成功，私人定制可以通过这个邮箱发送通知。");
                Print("测试邮件已发送，请检查收件箱。");db.Record("邮箱设置","测试邮件已发送");Save();
            }catch(Exception ex){Print("测试未成功 · "+MailOptions.Reason(ex),true);}
            finally{test.IsEnabled=true;}
        },"outline","mail",150,41);
        test.Into(buttons,1);
        Btn("保存设置",()=>{
            try{
                if(!TryReminderMinute(hh.Text,mm.Text,pm,out var minute)){
                    Print("时间无效，小时请填 1 至 12，分钟请填 0 至 59。",true);return;
                }
                var m=Read(false);var previous=db.Mail;var previousTime=db.ReminderMinute;
                db.Mail=m;db.ReminderMinute=minute;
                if(!Save()){db.Mail=previous;db.ReminderMinute=previousTime;Print("配置无法保存，请检查文件权限。",true);return;}
                secret.Clear();label.Text=m.Secret==""?"邮箱授权码":"邮箱授权码（已保存，留空沿用）";
                Print("邮箱设置已保存。"+(m.Enabled?"每天 "+Fmt.Clock(DateTime.Today.AddMinutes(minute))+" 检查是否仍开机。":"未关机提醒已关闭。"));
            }catch(Exception ex){Print(MailOptions.Reason(ex),true);}
        },"main","check",135,41).M(12).Into(buttons,2);
        buttons.M(0,17).Into(form);
        Card(form,19).M(0,15).Into(stack);
        DatabaseCard(()=>Read(true)).M(0,15).Into(stack);
        return stack;
    }

    internal static bool TryReminderMinute(string hour,string minute,bool pm,out int result)
    {
        result=0;
        if(!int.TryParse(hour,out int h)||h is <1 or >12||!int.TryParse(minute,out int m)||m is <0 or >59)return false;
        result=Fmt.Hour24(h,pm)*60+m;return true;
    }
    static TextBox ReminderNumber(int initial,bool hour)
    {
        var field=Number(initial,hour?"提醒小时":"提醒分钟").Sized(46,40);
        field.FontSize=19;field.ToolTip=hour?"输入 1 至 12，可用上下键调整":"输入 0 至 59，可用上下键调整";
        field.PreviewMouseLeftButtonDown+=(_,e)=>{
            if(field.IsKeyboardFocusWithin)return;
            field.Focus();field.SelectAll();e.Handled=true;
        };
        field.PreviewKeyDown+=(_,e)=>{
            if(e.Key is not (Key.Up or Key.Down))return;
            int min=hour?1:0,range=hour?12:60;
            if(!int.TryParse(field.Text,out int current))current=initial;
            field.Text=(min+(Math.Clamp(current-min,0,range-1)+range+(e.Key==Key.Up?1:-1))%range).ToString("00");
            field.SelectAll();e.Handled=true;
        };
        return field;
    }

    FrameworkElement History()
    {
        var outer=Rows(47,0);
        var bar=Cols(-1,0,-1,-1);
        Btn("返回软件设置",()=>Navigate(4),"soft","prev",128,34,13).Into(bar);
        T($"共 {db.History.Count} 条  ·  最多保留 500 条记录",13,Muted).M(16).Into(bar,1);
        Btn("导出记录",Export,"link","download",110,34,13).Into(bar,2);
        Btn("清空",()=>{if(Ask("清空记录","将清空本机的运行记录，无法恢复。")){db.History.Clear();Save();Navigate(3);}},"muted","trash",78,34,13).Into(bar,3);
        bar.M(0,0,0,10).Into(outer);
        var list=V();
        foreach(var log in db.History) {
            var row=Cols(171,132,0);
            T(log.At.ToString("MM-dd  ")+Fmt.Clock(log.At,true),13,Muted).Into(row);
            T(log.Title,13,Ink,true).M(0,0,7).Tip(log.Title).Into(row,1);
            Wrap(log.Text,13,Muted).Into(row,2);
            row.M(0,12,0,12).Into(list);
            Rule().Into(list);
        }
        if(db.History.Count==0){
            Card(V(IconBox("log",Blue,"#ECF5FF",54),T("暂无运行记录",16,Ink,true).Align().M(0,16),
                T("计划的启用、取消和执行结果都会显示在这里",13,Muted).Align().M(0,8)).Align()).Into(outer,0,1);
        }else Card(Scroll(list),16).Into(outer,0,1);
        return outer;
    }
    void Export()
    {
        var dlg=new Microsoft.Win32.SaveFileDialog{Filter="CSV 文件|*.csv|文本文件|*.txt",FileName="私人定制记录-"+DateTime.Now.ToString("yyyyMMdd")};
        if(dlg.ShowDialog(this)!=true)return;
        static string Csv(string s){
            var text=s.TrimStart();if(text.Length>0&&"=+-@".Contains(text[0]))s="'"+s;
            return "\""+s.Replace("\"","\"\"")+"\"";
        }
        try{
            var lines=db.History.Select(x=>dlg.FilterIndex==1?$"{Fmt.Stamp(x.At)},{Csv(x.Title)},{Csv(x.Text)}":$"{Fmt.Stamp(x.At)}  {x.Title}  {x.Text}");
            File.WriteAllLines(dlg.FileName,lines.Prepend(dlg.FilterIndex==1?"时间,项目,记录":"私人定制运行记录"),new UTF8Encoding(true));
            Toast("运行记录已导出");
        }catch(Exception ex){Toast("导出失败 · "+ex.Message);}
    }
}
