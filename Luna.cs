namespace QingTime;
public static class Luna
{
    static readonly ChineseLunisolarCalendar Cal = new();
    static readonly string[] Months={"正月","二月","三月","四月","五月","六月","七月","八月","九月","十月","冬月","腊月"};
    static readonly string[] Days={"初一","初二","初三","初四","初五","初六","初七","初八","初九","初十","十一","十二","十三","十四","十五","十六","十七","十八","十九","二十","廿一","廿二","廿三","廿四","廿五","廿六","廿七","廿八","廿九","三十"};
    public static bool Valid(DateTime d)=>d.Date>=Cal.MinSupportedDateTime&&d.Date<=Cal.MaxSupportedDateTime;
    static (int year,int month,int day,bool leap) Parts(DateTime d)
    {
        var y=Cal.GetYear(d);var m=Cal.GetMonth(d);
        var extra=Cal.GetLeapMonth(y);
        return(y,extra!=0&&m>=extra?m-1:m,Cal.GetDayOfMonth(d),m==extra);
    }
    public static bool Same(DateTime start,DateTime date)
    {
        if(!Valid(start)||!Valid(date))return false;
        var a=Parts(start);var b=Parts(date);
        return a.month==b.month&&a.day==b.day&&a.leap==b.leap;
    }
    public static string Short(DateTime date)
    {
        if(!Valid(date))return "";
        var (_,m,d,leap)=Parts(date);
        return (leap?"闰":"")+Months[m-1]+Days[d-1];
    }
    public static string Full(DateTime d)
    {
        if(!Valid(d))return "";
        int y=Cal.GetYear(d);
        return $"农历  {"甲乙丙丁戊己庚辛壬癸"[(y-4)%10]}{"子丑寅卯辰巳午未申酉戌亥"[(y-4)%12]}{"鼠牛虎兔龙蛇马羊猴鸡狗猪"[(y-4)%12]}年  "+Short(d);
    }
    public static string Hour(DateTime d)=>"子丑寅卯辰巳午未申酉戌亥"[(d.Hour+1)/2%12]+"时";
    public static string Cell(DateTime d,out bool holiday)
    {
        holiday=false;
        if(!Valid(d))return "";
        var(_,m,dd,leap)=Parts(d);
        string name=leap?"":(m,dd) switch{
            (1,1)=>"春节",(1,15)=>"元宵",(5,5)=>"端午",(7,7)=>"七夕",(8,15)=>"中秋",(9,9)=>"重阳",(12,8)=>"腊八",_=>""
        };
        if(m==12&&dd>=29&&Valid(d.AddDays(1))&&Cal.GetDayOfMonth(d.AddDays(1))==1)name="除夕";
        holiday=name!="";
        return holiday?name:dd==1?(leap?"闰":"")+Months[m-1]:Days[dd-1];
    }
}
