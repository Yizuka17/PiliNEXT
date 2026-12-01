using System.Text.Json.Nodes;

namespace PiliPiliNEXT.Core;

public static class SearchPreferences
{
    public static string[] AddHistory(IEnumerable<string> history,string word,int limit=100)
    {
        word=word.Trim();return (word.Length==0?history:new[]{word}.Concat(history)).Where(x=>!string.IsNullOrWhiteSpace(x)).Distinct(StringComparer.Ordinal).Take(Math.Max(0,limit)).ToArray();
    }
    public static string[] DecodeSuggestions(JsonNode? data)
    {
        var result=(data as JsonObject)?["result"]??data;
        var rows=result is JsonArray?result:(result as JsonObject)?["tag"];
        return rows.Items().OfType<JsonObject>().Select(x=>Json.Clean(x.Str("value",x.Str("term",x.Str("name"))))).Where(x=>x.Length>0).Distinct().Take(15).ToArray();
    }
}
public sealed partial class BiliClient
{
    public async Task<string[]> SearchSuggestionsAsync(string term,CancellationToken ct=default)
    {
        var data=await GetAsync("/x/web-interface/suggest",new(){["term"]=term,["highlight"]="0",["spmid"]="333.1365",["web_location"]="333.1365"},role:Incognito?-1:2,wbi:true,ct:ct);
        return SearchPreferences.DecodeSuggestions(data);
    }
    public async Task<string> SearchDefaultAsync(CancellationToken ct=default)
    {
        var data=await GetAsync("/x/web-interface/wbi/search/default",new(){["web_location"]="333.1365"},role:Incognito?-1:2,wbi:true,ct:ct);
        return data.Str("show_name",data.Str("name"));
    }
    public async Task<string[]> SearchDiscoveryAsync(CancellationToken ct=default)
    {
        var data=await GetAsync("https://app.bilibili.com/x/v2/search/recommend",new(){["build"]="8430300",["channel"]="master",["version"]="8.43.0",["c_locale"]="zh_CN",["mobi_app"]="android",["platform"]="android",["s_locale"]="zh_CN",["from"]="2"},role:Incognito?-1:2,ct:ct);
        return data["list"].Items().OfType<JsonObject>().Select(x=>x.Str("keyword",x.Str("show_name",x.Str("name")))).Where(x=>x.Length>0).Distinct().Take(20).ToArray();
    }
}
