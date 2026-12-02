using System.Text.Json.Nodes;
namespace PiliPiliNEXT.Core;
public sealed record SpacePrivacyField(string Key,string Label,int Group,bool Reverse,int? Value)
{
    public bool Enabled=>Value.HasValue&&(Reverse?Value==0:Value==1);
    public int Encode(bool enabled)=>enabled!=Reverse?1:0;
}
public static class AppearancePort
{
    public static readonly (uint Color,string Label)[] Colors=[(0xFF5CB67B,"默认绿"),(0xFFFF7299,"粉红色"),(0xFFF44336,"红色"),(0xFFFF9800,"橙色"),(0xFFFFC107,"琥珀色"),(0xFFFFEB3B,"黄色"),(0xFFCDDC39,"酸橙色"),(0xFF8BC34A,"浅绿色"),(0xFF4CAF50,"绿色"),(0xFF009688,"青色"),(0xFF00BCD4,"蓝绿色"),(0xFF03A9F4,"浅蓝色"),(0xFF2196F3,"蓝色"),(0xFF3F51B5,"靛蓝色"),(0xFF9C27B0,"紫色"),(0xFF673AB7,"深紫色"),(0xFF607D8B,"蓝灰色"),(0xFF795548,"棕色"),(0xFF9E9E9E,"灰色")];
    public static readonly string[] Destinations=["首页","动态","我的"];
    public static uint Seed(double value)
    {
        if(!double.IsFinite(value)||value<0||value>uint.MaxValue)return Colors[0].Color;
        var n=(uint)value;return n<Colors.Length?Colors[(int)n].Color:n>=0xFF000000?n:Colors[0].Color;
    }
    public static uint Mix(uint seed,uint baseColor,double ratio)
    {
        ratio=Math.Clamp(ratio,0,1);uint MixChannel(int shift)=>(uint)Math.Round(((seed>>shift)&255)*ratio+((baseColor>>shift)&255)*(1-ratio));
        return 0xFF000000|(MixChannel(16)<<16)|(MixChannel(8)<<8)|MixChannel(0);
    }
    public static int[] Navigation(JsonNode? value)
    {
        var selected=value.Items().Select(x=>int.TryParse(x.ToString(),out var n)?n:-1).Where(x=>x>=0&&x<Destinations.Length).Distinct().ToArray();
        return selected.Length==0?[0,1,2]:selected;
    }
    public static readonly (string Key,string Label,int Group,bool Reverse)[] PrivacyFields=[
        ("fav_video","公开我的收藏",0,false),("bangumi","公开我的追番追剧",0,false),("comic","公开我的追漫",0,false),("coins_video","公开最近投币的视频",0,false),("likes_video","公开最近点赞的视频",0,false),("played_game","公开最近玩过的游戏",0,false),("dress_up","公开拥有的粉丝装扮",0,false),("disable_following","公开我的关注列表",0,true),("disable_show_fans","公开我的粉丝列表",0,true),
        ("close_space_medal","公开佩戴的粉丝勋章",1,true),("only_show_wearing","勋章墙公开显示所有粉丝勋章",1,true),("disable_show_school","公开学校信息",1,true),
        ("live_playback","投稿视频列表中展现直播回放",2,false),("charge_video","投稿视频列表中展现包月充电专属视频",2,false),("lesson_video","投稿视频列表中展现课堂视频",2,false)];
    public static SpacePrivacyField[] Privacy(JsonNode data)=>PrivacyFields.Select(x=>{var n=data["privacy"].Long(x.Key,-1);return new SpacePrivacyField(x.Key,x.Label,x.Group,x.Reverse,n is 0 or 1?(int)n:null);}).ToArray();
}
public sealed partial class BiliClient
{
    public async Task<SpacePrivacyField[]> SpacePrivacyAsync(CancellationToken ct)
    {
        if(Incognito||!HasMainAccount)throw new InvalidOperationException("请先登录");
        return AppearancePort.Privacy(await GetAsync("/x/space/setting/app",new(){["mid"]=_backup.Mid()},ct:ct));
    }
    public async Task SaveSpacePrivacyAsync(IReadOnlyDictionary<string,int> fields,CancellationToken ct)
    {
        if(Incognito||!HasMainAccount||fields.Count==0||fields.Any(x=>x.Value is not (0 or 1)||!AppearancePort.PrivacyFields.Any(f=>f.Key==x.Key)))throw new InvalidOperationException("空间设置无效");
        ct.ThrowIfCancellationRequested();
        await PostAsync("/x/space/privacy/batch/modify",fields.ToDictionary(x=>x.Key,x=>x.Value.ToString()),ct:ct);
    }
}

public sealed record RecommendedTopic(long Id,string Name,long Views,long Discussions);
public static class RecommendedTopicPolicy
{
    public static RecommendedTopic[] Decode(JsonNode data)=>data["topic_items"].Items().OfType<JsonObject>().Take(25).Select(x=>new RecommendedTopic(x.Long("id"),x.Str("name"),Math.Max(0,x.Long("view")),Math.Max(0,x.Long("discuss")))).Where(x=>x.Id>0&&x.Name.Length>0).ToArray();
}
public sealed partial class BiliClient
{
    public async Task<RecommendedTopic[]> RecommendedTopicsAsync(CancellationToken ct)=>RecommendedTopicPolicy.Decode(await GetAsync("/x/topic/web/dynamic/rcmd",new(){["source"]="Web",["page_size"]="25",["web_location"]="333.1365"},ct:ct));
}
