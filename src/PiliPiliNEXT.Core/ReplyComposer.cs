using System.Text.Json.Nodes;

namespace PiliPiliNEXT.Core;

public sealed record ComposerEmote(string Text,string Url,bool IsImage)
{
    public Uri? ImageUri=>IsImage&&Uri.TryCreate(Url,UriKind.Absolute,out var uri)?uri:null;
}
public sealed record ComposerEmotePackage(string Name,List<ComposerEmote> Emotes);
public sealed record ComposerMention(long Mid,string Name,string Face,string Group);
public sealed record ComposerDraft(string Text,Dictionary<string,long> Mentions)
{
    // The source serializes the raw name (without @) as the at_name_to_mid key.
    public static Dictionary<string,long> ActiveMentions(string message,IReadOnlyDictionary<string,long>? mentions)
    {
        var result=new Dictionary<string,long>();
        if(mentions is null)return result;
        foreach(var (name,mid) in mentions)
        {
            if(name.Length==0||mid<=0)continue;
            var token="@"+name;var start=0;
            while(start<message.Length)
            {
                var index=message.IndexOf(token,start,StringComparison.Ordinal);if(index<0)break;
                var end=index+token.Length;
                if(end==message.Length||char.IsWhiteSpace(message[end])||char.IsPunctuation(message[end])){result.TryAdd(name,mid);break;}
                start=end;
            }
        }
        return result;
    }
}
public sealed partial class BiliClient
{
    public Task<List<ComposerEmotePackage>> ReplyEmotesAsync(CancellationToken ct=default)=>ComposerEmotesAsync("reply",ct);
    public async Task<List<ComposerEmotePackage>> ComposerEmotesAsync(string business,CancellationToken ct=default)
    {
        var data=await GetAsync("/x/emote/user/panel/web",new(){["business"]=business,["web_location"]="333.1245"},ct:ct);
        return DecodeComposerEmotes(data);
    }
    public static List<ComposerEmotePackage> DecodeComposerEmotes(JsonNode data)
    {
        return data["packages"].Items().Select((package,index)=>new ComposerEmotePackage(package.Str("text","表情 "+(index+1)),package["emote"].Items().Select(e=>new ComposerEmote(e.Str("text"),Json.ImageUrl(e.Str("url")),package.Long("type")!=4&&e.Str("url").Length>0)).Where(e=>e.Text.Length>0).ToList())).Where(p=>p.Emotes.Count>0).ToList();
    }
    public async Task<List<ComposerMention>> ReplyMentionsAsync(string keyword,CancellationToken ct=default)
    {
        var query=new Dictionary<string,string>{["web_location"]="333.1365"};if(keyword.Length>0)query["keyword"]=keyword;
        var data=await GetAsync("/x/polymer/web-dynamic/v1/mention/search",query,ct:ct);
        return DecodeComposerMentions(data);
    }
    public static List<ComposerMention> DecodeComposerMentions(JsonNode data)
    {
        return data["groups"].Items().SelectMany(g=>g["items"].Items().Select(i=>new ComposerMention(i.Long("uid"),i.Str("name"),Json.ImageUrl(i.Str("face")),g.Str("group_name")))).Where(i=>i.Mid>0&&i.Name.Length>0).DistinctBy(i=>i.Mid).ToList();
    }
}
