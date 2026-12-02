using System.Globalization;
using System.Text.Json.Nodes;
namespace PiliPiliNEXT.Core;
public sealed record LiveMedal(string Name,int Level,long Owner,uint Background,uint Foreground);
public sealed record LiveEmote(string Key,string Url,double Width,double Height,bool Official);
public sealed record LiveReply(long Mid,string Name);
public sealed record LivePaidMessage(long Id,long Price,long Start,long End,uint Background,uint Bottom,uint PriceColor,uint FontColor,string Face);
public sealed record LiveTextPart(string Text,LiveEmote? Emote=null);
public sealed record LiveShield(string[] Keywords,HashSet<long> Users)
{
    public static LiveShield Empty=>new([],[]);
    public bool Blocks(LiveEvent value)=>Users.Contains(value.Mid)||Keywords.Any(x=>value.Text.Contains(x,StringComparison.Ordinal));
    public static LiveShield Decode(JsonNode? data)
    {
        var shield=data?["shield_info"] as JsonObject;
        return new(shield?["keyword_list"].Items().Select(x=>x.ToString()).Where(x=>x.Length is >0 and <=256).Distinct().Take(1000).ToArray()??[],
            shield?["shield_user_list"].Items().OfType<JsonObject>().Select(x=>x.Long("uid")).Where(x=>x>0).Take(5000).ToHashSet()??[]);
    }
}
public static class LiveRich
{
    private static string Bounded(string text,int max)=>text.Length<=max?text:text[..max];
    public static uint Color(string text,uint fallback)
    {
        text=text.TrimStart('#');
        if(text.Length==6&&uint.TryParse(text,NumberStyles.HexNumber,CultureInfo.InvariantCulture,out var rgb))return 0xFF000000|rgb;
        return text.Length==8&&uint.TryParse(text,NumberStyles.HexNumber,CultureInfo.InvariantCulture,out var argb)?argb:fallback;
    }
    public static string Image(string url)
    {
        if(!Uri.TryCreate(Json.ImageUrl(url),UriKind.Absolute,out var uri)||uri.Scheme!="https"||uri.UserInfo.Length>0)return "";
        return uri.Host.EndsWith(".hdslb.com",StringComparison.OrdinalIgnoreCase)||uri.Host.EndsWith(".biliimg.com",StringComparison.OrdinalIgnoreCase)?uri.AbsoluteUri:"";
    }
    public static LiveMedal? Medal(JsonNode? value)
    {
        if(value is not JsonObject||value.Long("is_light")!=1||value.Str("name").Length==0)return null;
        return new(Bounded(value.Str("name"),40),(int)Math.Clamp(value.Long("level"),0,999),value.Long("ruid"),Color(value.Str("v2_medal_color_start"),0xFF5677B0),Color(value.Str("v2_medal_color_text"),0xFFFFFFFF));
    }
    public static LiveEmote? Emote(JsonNode? value,string key="")
    {
        if(value is not JsonObject)return null;var url=Image(value.Str("url"));if(url.Length==0)return null;
        var unique=value.Str("emoticon_unique");var width=value.Double("width",24);var height=value.Double("height",width);
        if(!double.IsFinite(width)||!double.IsFinite(height)||width<=0||height<=0)return null;
        return new(Bounded(key,128),url,Math.Clamp(width,8,256),Math.Clamp(height,8,256),unique.StartsWith("official_",StringComparison.Ordinal));
    }
    public static LiveEmote[] Emotes(JsonNode? value)=>value is JsonObject obj?obj.Take(64).Where(x=>x.Key.Length is >0 and <=128).Select(x=>Emote(x.Value,x.Key)).OfType<LiveEmote>().ToArray():[];
    public static LiveReply? Reply(JsonNode? value)=>value.Long("reply_mid")>0?new(value.Long("reply_mid"),Bounded(value.Str("reply_uname"),80)):null;
    public static JsonObject Extra(JsonNode? value)
    {
        if(value is JsonObject obj)return obj;
        if(value is JsonValue&&value.ToString().Length<=65536){try{return JsonNode.Parse(value.ToString()) as JsonObject??new();}catch(System.Text.Json.JsonException){}}
        return new();
    }
    public static LiveEvent Chat(string kind,string text,string name,long mid,uint color,JsonNode? user,JsonNode? extra,JsonNode? unique,string id="")
        =>new(kind,Bounded(text,4000),Bounded(name,100),mid,color,Medal(user is JsonObject?user["medal"]:null),Emote(unique),Emotes(extra is JsonObject?extra["emots"]:null),Reply(extra),Bounded(id.Length>0?id:extra.Str("id_str"),128));
    public static LiveEvent Paid(JsonObject value,string kind="superchat")
    {
        var user=value["user_info"] as JsonObject;var uinfo=value["uinfo"] as JsonObject;var id=value.Long("id");
        return new(kind,Bounded(value.Str("message"),4000),Bounded(user.Str("uname"),100),value.Long("uid"),0xffffff,
            Medal(uinfo?["medal"]),Id:id>0?"sc:"+id:"",
            Paid:new(id,Math.Clamp(value.Long("price"),0,10000000),value.Long("start_time"),value.Long("end_time"),
                Color(value.Str("background_color"),0xFFEDF5FF),Color(value.Str("background_bottom_color"),0xFF2A60B2),Color(value.Str("background_price_color"),0xFF7497CD),Color(value.Str("message_font_color"),0xFFFFFFFF),Image(user.Str("face"))),Report:new(value.Long("ts"),"",0,value.Str("token")));
    }
    public static LiveEvent[] PaidHistory(JsonNode data)=>data["list"].Items().OfType<JsonObject>().Take(100).Select(x=>Paid(x,"superchat-history")).Where(x=>x.Text.Length>0).ToArray();
    public static bool ShowPaid(LiveEvent value,int mode,long now)=>mode!=2&&value.Paid is {} paid&&(mode==1||paid.End>now);
    public static LiveTextPart[] Parts(LiveEvent value)
    {
        if(value.UniqueEmote is {} unique)return [new(value.Text,unique)];
        var emotes=(value.Emotes??[]).Where(x=>x.Key.Length>0).OrderByDescending(x=>x.Key.Length).ToArray();
        if(emotes.Length==0)return [new(value.Text)];
        var result=new List<LiveTextPart>();var text=value.Text;var offset=0;
        while(offset<text.Length&&result.Count<128)
        {
            var next=emotes.Select(x=>(Emote:x,Index:text.IndexOf(x.Key,offset,StringComparison.Ordinal))).Where(x=>x.Index>=0).OrderBy(x=>x.Index).FirstOrDefault();
            if(next.Emote is null)break;
            if(next.Index>offset)result.Add(new(text[offset..next.Index]));
            result.Add(new(next.Emote.Key,next.Emote));offset=next.Index+next.Emote.Key.Length;
        }
        if(offset<text.Length)result.Add(new(text[offset..]));return result.ToArray();
    }
}
public sealed partial class BiliClient
{
    public async Task<LiveShield> LiveShieldAsync(long room,CancellationToken ct)
        =>!HasMainAccount||Incognito?LiveShield.Empty:LiveShield.Decode(await GetAsync(LiveBase+"/xlive/web-room/v1/index/getInfoByUser",new(){["room_id"]=room.ToString(),["from"]="0",["not_mock_enter_effect"]="1",["web_location"]="444.8"},wbi:true,ct:ct));
    public async Task<LiveEvent[]> LivePaidHistoryAsync(long room,CancellationToken ct)
        =>LiveRich.PaidHistory(await GetAsync(LiveBase+"/av/v1/SuperChat/getMessageList",new(){["room_id"]=room.ToString()},ct:ct));
}
