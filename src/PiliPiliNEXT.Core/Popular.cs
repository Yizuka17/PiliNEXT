namespace PiliPiliNEXT.Core;

public sealed record PopularIssue(int Number,string Name);
public sealed record PopularPage(List<VideoCard> Videos,long MediaId,string Label,string Reminder);

public sealed partial class BiliClient
{
    // http/video.dart::popularSeriesList,popularSeriesOne,popularPrecious.
    public async Task<List<PopularIssue>> PopularIssuesAsync(CancellationToken ct=default)
    {
        var data=await GetAsync("/x/web-interface/popular/series/list",new(){["web_location"]="333.934"},role:2,wbi:true,ct:ct,headers:new(){["origin"]="https://www.bilibili.com",["referer"]="https://www.bilibili.com/v/popular/weekly"});
        return data["list"].Items().Select(x=>new PopularIssue((int)x.Long("number"),x.Str("name"))).ToList();
    }
    public async Task<PopularPage> PopularAsync(bool precious,int number=0,int page=1,CancellationToken ct=default)
    {
        var data=await GetAsync(precious?"/x/web-interface/popular/precious":"/x/web-interface/popular/series/one",precious?new(){["page_size"]="100",["page"]=page.ToString(),["web_location"]="333.934"}:new(){["number"]=number.ToString(),["web_location"]="333.934"},role:2,wbi:true,ct:ct,headers:new(){["origin"]="https://www.bilibili.com",["referer"]=precious?"https://www.bilibili.com/v/popular/history":"https://www.bilibili.com/v/popular/weekly?num="+number});
        return new(data["list"].Items().Select(VideoCard.From).ToList(),precious?data.Long("media_id"):data["config"].Long("media_id"),data["config"].Str("label"),data.Str("reminder"));
    }
}
