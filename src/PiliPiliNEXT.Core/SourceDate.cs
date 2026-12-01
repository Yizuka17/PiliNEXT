namespace PiliPiliNEXT.Core;

public static class SourceDate
{
    // utils/date_utils.dart::dateFormat. Evaluate when a row is created; no hidden clock updates.
    public static string Format(long seconds,DateTimeOffset? current=null)
    {
        if(seconds<=0)return"";var now=(current??DateTimeOffset.Now).ToLocalTime();var date=DateTimeOffset.FromUnixTimeSeconds(seconds).ToLocalTime();var diff=now-date;
        if(diff.TotalMinutes<1)return"刚刚";if(diff.TotalMinutes<60)return(int)diff.TotalMinutes+"分钟前";if(diff.TotalHours<24)return(int)diff.TotalHours+"小时前";
        var days=(now.Date-date.Date).Days;if(days==1)return"昨天 "+date.ToString("HH:mm");if(days<4)return days+"天前";return date.ToString(now.Year==date.Year?"MM-dd":"yyyy-MM-dd");
    }
}
