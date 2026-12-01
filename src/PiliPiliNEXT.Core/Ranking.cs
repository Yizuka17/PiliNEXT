using System.Text.RegularExpressions;

namespace PiliPiliNEXT.Core;

public sealed record RankCategory(string Name,int? Rid=null,int? SeasonType=null)
{
    // models/common/rank_type.dart: preserve all categories and their original ordering.
    public static IReadOnlyList<RankCategory> All{get;}=new RankCategory[]{new("全站",0),new("番剧",SeasonType:1),new("国创",SeasonType:4),new("动画",1005),new("音乐",1003),new("舞蹈",1004),new("游戏",1008),new("知识",1010),new("科技",1012),new("运动",1018),new("汽车",1013),new("美食",1020),new("动物",1024),new("鬼畜",1007),new("时尚",1014),new("娱乐",1002),new("影视",1001),new("记录",SeasonType:3),new("电影",SeasonType:2),new("剧集",SeasonType:5),new("综艺",SeasonType:7)};
}

public sealed partial class BiliClient
{
    // pages/rank/zone/controller.dart::customGetData and http/video.dart rank methods.
    public async Task<List<VideoCard>> RankingAsync(RankCategory category,CancellationToken ct=default)
    {
        if(category.Rid is int rid){var data=await GetAsync("/x/web-interface/ranking/v2",new(){["rid"]=rid.ToString(),["type"]="all"},role:2,wbi:true,ct:ct);return data["list"].Items().Select(VideoCard.From).ToList();}
        var pgc=await GetAsync(category.SeasonType==1?"/pgc/web/rank/list":"/pgc/season/rank/web/list",new(){["day"]="3",["season_type"]=category.SeasonType.ToString()!},role:2,wbi:true,ct:ct);
        return pgc["list"].Items().Select(x=>
        {
            var route=Regex.Match(x.Str("url"),@"(?:/|\b)(ss|ep)(\d+)");var id=route.Success&&long.TryParse(route.Groups[2].Value,out var parsed)?parsed:0;
            var kind=route.Success?route.Groups[1].Value:"";return new VideoCard("",0,x.Str("title"),Json.ImageUrl(x.Str("cover")),x["new_ep"].Str("index_show"),0,"",Json.Count(x["stat"].Long("view")),DanmakuCount:Json.Count(x["stat"].Long("follow")),SeasonId:kind=="ss"?id:x.Long("season_id"),EpisodeId:kind=="ep"?id:0);
        }).ToList();
    }
}
