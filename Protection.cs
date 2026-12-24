namespace QingTime;
public sealed partial class Shell
{
    internal Window Protection(Plan? current)
    {
        var sheet=new Sheet("防误关机与提醒","guard",472);
        var f=sheet.Form;
        bool protect=db.Guard;
        var pref=Cols(0,-1);
        V(T("防误关机",15,Ink,true),T("应用于所有电源计划",12,Muted).M(0,4)).Into(pref);
        Switch(protect,v=>protect=v,"防误关机开关").Into(pref,1);
        pref.Into(f);
        var steps=V();
        void Step(string icon,string title,string desc,string fg=Blue)
        {
            var g=Cols(-1,0);
            IconBox(icon,fg,White,33).M(0,0,12).Into(g);
            V(T(title,14,Ink,true),Wrap(desc,12).M(0,2)).Into(g,1);
            g.M(0,5,0,5).Into(steps);
        }
        Step("clock","提前 15 分钟检查","检查最近 15 分钟内的键盘和鼠标操作。");
        Step("restart","有操作就顺延 20 分钟","只改变本次执行时间，再按新时间复查，直到空闲。",Teal);
        Step("bell","弹窗期间仍然检测","倒计时中使用键鼠会退出倒计时，顺延后再检测。");
        Box(steps,"#EFF6FF",14,13).M(0,16).Into(f);
        var s=current?.Lead??300;int[] opts={180,300,900};
        if(current!=null){
            Field("提前弹窗提醒  ·  "+current.Name,Well(Selector(opts.Select(Fmt.Lead).ToArray(),Array.IndexOf(opts,s),i=>s=opts[i]))).M(0,16).Into(f);
            if(current.Opened)Wrap("本次弹窗已出现，提前时间从下一次起生效。",12).M(0,6).Into(f);
        }
        var actions=Cols(0,-1,-1);
        Btn("取消",sheet.Close,"muted","",79,40).Into(actions,1);
        Btn("保存设置",()=>{
            if(current!=null&&db.Plans.Contains(current))current.Lead=s;
            db.Guard=protect;
            bool ok=Save(); sheet.Close();Navigate(0); if(ok)Toast("提醒设置已更新");
        },"main","check",130,40).M(10).Into(actions,2);
        actions.M(0,18).Into(f);
        return sheet;
    }
    void GuardDialog(Plan? plan){var w=Protection(plan);w.Owner=this;w.ShowDialog();}
}
