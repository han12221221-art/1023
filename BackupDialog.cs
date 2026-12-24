namespace QingTime;

public sealed partial class Shell
{
    FrameworkElement DatabaseCard(Func<MailOptions> readMail)
    {
        var row=Cols(-1,0,-1,-1);
        IconBox("database",Teal,"#E4F8F4",41).M(0,0,13).Into(row);
        var status=T("手动发送加密邮件附件，换电脑也能恢复。",12,Muted);
        void Report(string s,bool fail=false){
            status.Text=s;status.ToolTip=s;status.Foreground=B(fail?Red:Teal);
            Toast(s);
        }
        V(T("数据备份与恢复",15,Ink,true),status.M(0,5)).Align(HorizontalAlignment.Stretch).M(0,0,8).Into(row,1);
        Btn("立即备份",()=>{
            if(simulated)return;
            MailOptions mail;
            try{mail=readMail();}
            catch(Exception e){Report(MailOptions.Reason(e),true);return;}
            var prompt=BackupPrompt(mail.Receiver,async (password,remember)=>{
                var data=BackupData.Snapshot(db,DateTimeOffset.Now);
                var bytes=await Task.Run(()=>BackupFile.Seal(data,password));
                var cached=remember?BackupFile.Remember(password):"";
                if(quitting)return;
                await mail.Send("私人定制数据库备份｜"+data.Created.ToString("yyyy-MM-dd"),
                    "附件为已加密的私人定制数据库。请保存附件，再在「邮箱设置」中选择「导入数据库」，输入本次备份密码。请勿将密码与附件放在一起。",bytes);
                db.LocalBackupSecret=cached;
                db.Record("数据备份","数据库已作为加密附件发送");
                if(!Save())Report("已发送，未能保存本机设置。",true);
                else Report("已发送 "+BackupFile.Name+"，请检查收件箱。");
            });
            prompt.Owner=this;prompt.ShowDialog();
        },"main","mail",126,39,13).Into(row,2);
        Btn("导入数据库",()=>{
            if(simulated)return;
            var file=new Microsoft.Win32.OpenFileDialog{
                Title="选择下载的私人定制数据库",Filter="私人定制数据库 (*.srdz)|*.srdz",CheckFileExists=true,Multiselect=false
            };
            if(file.ShowDialog(this)!=true)return;
            BackupData? decoded=null;string password="";
            var prompt=BackupPrompt(null,async (pw,_)=>{
                decoded=await Task.Run(()=>BackupFile.Read(file.FileName,pw));password=pw;
            },Path.GetFileName(file.FileName));
            prompt.Owner=this;prompt.ShowDialog();
            if(decoded==null||quitting)return;
            var preview=RestorePreview(decoded,password);
            preview.Owner=this;preview.ShowDialog();
        },"outline","download",132,39,13).M(12).Into(row,3);
        return Card(row,16);
    }

    internal Sheet BackupPrompt(string? receiver,Func<string,bool,Task> run,string? file=null)
    {
        bool sending=receiver!=null,hasSecret=db.LocalBackupSecret.Length>0;
        var dlg=new Sheet(sending?"加密备份":"读取数据库","database",480);
        var who=Wrap(sending?"收件邮箱  "+receiver:"备份文件  "+file,13,Ink);
        Box(who,Light,11,12).Into(dlg.Form);
        Wrap(sending?"发送计划、日程、备忘、专注统计及偏好设置。附件不含邮箱授权码、日历授权码或 API Key。":
            "解密后先预览内容。选择导入方式前，现有数据不会改变。",13).M(0,13).Into(dlg.Form);
        var use=new CheckBox{Content="使用本机记住的备份密码",IsChecked=hasSecret,Foreground=B(Ink)};
        if(hasSecret)use.M(0,16).Into(dlg.Form);
        var password=new PasswordBox{MaxLength=128}.Tip("备份密码");
        var repeat=new PasswordBox{MaxLength=128}.Tip("确认备份密码");
        var remember=new CheckBox{Content="让 Windows 在本机记住备份密码",Foreground=B(Ink),IsChecked=false};
        var fields=V(Field(sending?"设置备份密码（至少 8 个字符）":"请输入备份时设置的密码",password)).M(0,15).Into(dlg.Form);
        if(sending){
            Field("再次输入密码",repeat).M(0,12).Into(fields);
            remember.M(0,15).Into(fields);
        }
        void ShowFields(){
            fields.Visibility=use.IsChecked==true?Visibility.Collapsed:Visibility.Visible;
            if(fields.Visibility==Visibility.Visible)password.Focus();
        }
        use.Click+=(_,_)=>ShowFields();ShowFields();
        var hint=Wrap(sending?"请单独记好密码。换机后仍需输入，忘记将无法解密。":"备份密码与邮箱授权码、软件预设解锁码相互独立。",12,Muted).M(0,13).Into(dlg.Form);
        var actions=Cols(0,-1,-1).M(0,18).Into(dlg.Form);
        Btn("取消",dlg.Close,"muted","",83,40).M(0,0,10).Into(actions,1);
        bool busy=false;
        dlg.Closing+=(_,e)=>{if(busy&&!quitting)e.Cancel=true;};
        dlg.Closed+=(_,_)=>{password.Clear();repeat.Clear();};
        var start=Btn(sending?"加密并发送":"解密并预览",()=>{},"main",sending?"mail":"lock",142,40).Into(actions,2);
        start.IsDefault=true;
        start.Click+=async (_,_)=>{
            if(busy||simulated)return;
            bool stored=use.IsChecked==true;
            string pass;
            try{pass=stored?BackupFile.Recall(db.LocalBackupSecret):password.Password;}
            catch{use.IsChecked=false;ShowFields();hint.Text="无法读取本机保存的密码，请手动输入。";hint.Foreground=B(Red);return;}
            hint.Foreground=B(Red);
            if(string.IsNullOrWhiteSpace(pass)||pass.Length<8){hint.Text="请输入至少 8 个字符的独立备份密码。";return;}
            if(sending&&!stored&&pass!=repeat.Password){hint.Text="两次输入的密码不一致。";return;}
            hint.Text=sending?"正在加密并发送，请稍候…":"正在解密并核对数据…";hint.Foreground=B(Blue);
            busy=true;dlg.IsEnabled=false;
            try{
                await run(pass,stored||remember.IsChecked==true);
                busy=false;dlg.Close();
            }catch(Exception ex){
                if(stored){use.IsChecked=false;ShowFields();}
                hint.Text=ex is InvalidDataException?ex.Message:sending?"备份未完成 · "+MailOptions.Reason(ex):"无法读取文件，请检查文件位置和权限。";
                hint.Foreground=B(Red);
            }finally{busy=false;dlg.IsEnabled=true;}
        };
        dlg.ContentRendered+=(_,_)=>{if(!hasSecret)password.Focus();};
        return dlg;
    }

    internal Sheet RestorePreview(BackupData data,string password)
    {
        var dlg=new Sheet("预览数据库","database",535);
        T("备份时间    "+Fmt.Stamp(data.Created.LocalDateTime),14,Ink,true).Into(dlg.Form);
        var counts=Cols(0,0,0);
        int reminders=data.Plans.Count(p=>p.Reminder);
        void Count(int i,int value,string name){
            V(T(value.ToString(),25,Blue,true,true).Align(),T(name,13,Muted).Align().M(0,4)).Into(counts,i);
        }
        Count(0,data.Notes.Count,"备忘录");Count(1,reminders,"日程提醒");Count(2,data.Plans.Count-reminders,"电源计划");
        Box(counts,Light,12,14).M(0,15).Into(dlg.Form);
        T($"累计专注 {data.Focus.Values.Sum(x=>(long)x.Minutes)} 分钟     ·     每日未关机提醒 {Fmt.Clock(DateTime.Today.AddMinutes(data.Settings.ReminderMinute))}",
            13,Muted).M(0,13).Into(dlg.Form);
        Rule().M(0,17,0,14).Into(dlg.Form);
        T("合并导入",14,Blue,true).Into(dlg.Form);
        Wrap("添加缺少的记录，重复项保留本机版本，沿用当前设置。",13).M(0,4).Into(dlg.Form);
        T("覆盖恢复",14,Ink,true).M(0,13).Into(dlg.Form);
        Wrap("替换计划、日程、备忘、专注统计和偏好。先用本次导入密码加密保存现有数据，保留本机账号及密钥。",13).M(0,4).Into(dlg.Form);
        var hint=Wrap("导入的电源计划默认暂停，核对并保存后才会执行。",13,"#A55B07");
        Box(hint,"#FFF6E6",10,11).M(0,14).Into(dlg.Form);
        bool busy=false;
        dlg.Closing+=(_,e)=>{if(busy&&!quitting)e.Cancel=true;};
        async void RestoreData(bool replace){
            if(simulated||busy||quitting)return;
            if(replace&&MessageBox.Show(dlg,"确定覆盖当前数据吗？恢复前的加密副本将保存在以下文件夹，可用本次导入密码重新导入。\n\n"+
                BackupFile.RollbackPath,"确认覆盖恢复",MessageBoxButton.OKCancel,MessageBoxImage.Warning,MessageBoxResult.Cancel)!=MessageBoxResult.OK)return;
            busy=true;dlg.IsEnabled=false;
            string? rollback=null;
            try{
                if(replace){
                    hint.Text="正在加密保存原数据…";
                    var revision=savedRevision;
                    var snapshot=BackupData.Snapshot(db,DateTimeOffset.Now);
                    rollback=await Task.Run(()=>BackupFile.SaveRollback(BackupFile.RollbackPath,snapshot,password));
                    if(quitting)return;
                    if(revision!=savedRevision)throw new InvalidDataException("本机数据刚有更新，请重新确认恢复。");
                }
                var candidate=data.Prepare(db,replace,DateTime.Now);
                db.CommitImport(candidate,Disk.Save);
                savedRevision++;storageError=false;
            }catch(Exception e){
                hint.Foreground=B(Red);
                hint.Text=e is InvalidDataException?e.Message:"保存失败，原数据未改动。请检查磁盘空间与文件权限。";
                return;
            }finally{busy=false;dlg.IsEnabled=true;}
            if(replace){
                ShutdownObserver.Disarm();
                foreach(var alarm in warnings.Values.ToList())alarm.End();
                warnings.Clear();
                try{hotkey?.Bind(db.CaptureShortcut);}catch{Bubble("请到小工具页重新设置截图快捷键。");}
            }
            selected=Guid.Empty;query="";memoRange=0;
            dlg.Close();Navigate(5);
            if(rollback==null)Toast("合并完成，原有记录和计划状态已保留。");
            else MessageBox.Show(this,"覆盖恢复完成。导入的电源计划已暂停。\n\n恢复前的副本可通过「导入数据库」读取，密码与刚导入的文件相同。\n\n"+rollback,
                "数据备份与恢复",MessageBoxButton.OK,MessageBoxImage.Information);
        }
        var actions=Cols(-1,0,-1,-1).M(0,18).Into(dlg.Form);
        Btn("取消",dlg.Close,"muted","",74,40).Into(actions);
        Btn("覆盖恢复",()=>RestoreData(true),"outline","",110,40).M(0,0,10).Into(actions,2);
        Btn("合并导入",()=>RestoreData(false),"main","check",132,40).Into(actions,3);
        return dlg;
    }
}
