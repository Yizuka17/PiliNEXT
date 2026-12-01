using System.Text.Json.Nodes;

namespace PiliPiliNEXT.Core;

public sealed record ArticleBlock(JsonNode Raw);
public sealed record ArticleContent(string Id,string Title,string Author,string Face,long AuthorId,string Date,long CommentId,int CommentType,string DynamicId,List<ArticleBlock> Blocks,JsonNode Stats,string Html="",string Blocked="",bool IsLegacy=false,bool ShowHeader=true);
public sealed record TopicPage(List<DynamicEntry> Entries,string Offset,bool HasMore,List<PgcOption> Sorts,int Sort);
public sealed partial class BiliClient
{
    public async Task<JsonNode> PostJsonAsync(string path,JsonObject payload,CancellationToken ct=default,int role=0,Dictionary<string,string>? query=null,bool signed=false)
    {
        if(_backup.Mid(role)=="0")throw new InvalidOperationException("请先登录。");var values=query is null?new Dictionary<string,string>():new(query);values["csrf"]=_backup.Csrf(role);if(signed)values=Sign(values,await GetWbiKeyAsync(ct),DateTimeOffset.UtcNow.ToUnixTimeSeconds());
        using var request=new HttpRequestMessage(HttpMethod.Post,"https://api.bilibili.com"+path+"?"+Query(values)){Content=new StringContent(payload.ToJsonString(),System.Text.Encoding.UTF8,"application/json")};AddCookie(request,role);
        using var response=await _http.SendAsync(request,ct);response.EnsureSuccessStatusCode();var root=JsonNode.Parse(await response.Content.ReadAsStringAsync(ct))??throw new FormatException("服务器返回了空数据。");if(root.Long("code")!=0)throw new BiliApiException((int)root.Long("code"),root.Str("message","操作失败"));return root["data"]??root["result"]??root;
    }
    public Task<JsonNode> ArticleFavoriteAsync(string id,bool favorite,CancellationToken ct=default)=>PostJsonAsync("/x/community/cosmo/interface/simple_action",new(){["entity"]=new JsonObject{["object_id_str"]=id,["type"]=new JsonObject{["biz"]=2}},["action"]=favorite?3:4},ct);
    public Task<JsonNode> DynamicLikeAsync(string id,bool like,CancellationToken ct=default)=>PostJsonAsync("/x/dynamic/feed/dyn/thumb",new(){["dyn_id_str"]=id,["up"]=like?1:2,["spmid"]="333.1365.0.0"},ct);
    private const string OpusFeatures="onlyfansVote,onlyfansAssetsV2,onlyfansOpusCard,decorationCard,htmlNewStyle,ugcDelete,editable,opusPrivateVisible,opusTribeeApprovedThread,opusTribeeRejectThread,opusTribeeFeatured,opusTribeeModifyCategory,opusTribeeRemoveThread,opusTribeeCoin,tribeeEdit,avatarAutoTheme,avatarTypeOpus,sunflowerStyle,articleEnhance,cardsEnhance,eva3CardOpus,eva3CardVideo,eva3CardComment,eva3CardVote,eva3CardUser";
    private const string TopicFeatures="itemOpusStyle,listOnlyfans,opusBigCover,onlyfansVote,decorationCard,onlyfansAssetsV2,forwardListHidden,ugcDelete,onlyfansQaCard,commentsNewVersion,avatarAutoTheme,sunflowerStyle,cardsEnhance,eva3CardOpus,eva3CardVideo,eva3CardComment,eva3CardVote,eva3CardUser";
    internal static JsonNode UnwrapOgv(JsonNode data)=>data["video_info"]??throw new BiliApiException((int)data["not_playable_reason"].Long("code"),data["not_playable_reason"].Str("message","没有可播放的视频流。"));
    // pages/article/controller.dart::queryOpus,queryRead, http/dynamics.dart::opusDetail,articleView.
    public async Task<ArticleContent> ArticleAsync(string id,bool read=false,CancellationToken ct=default)
    {
        if(read)
        {
            var data=await GetAsync("/x/article/view",new(){["id"]=id,["gaia_source"]="main_web",["web_location"]="333.976"},wbi:true,ct:ct);
            var info=await GetAsync("/x/article/viewinfo",new(){["id"]=id,["mobi_app"]="pc",["from"]="web",["gaia_source"]="main_web"},wbi:true,ct:ct);var count=info["stats"];var stats=new JsonObject{["comment"]=new JsonObject{["count"]=count.Long("reply")},["forward"]=new JsonObject{["count"]=count.Long("share")},["like"]=new JsonObject{["count"]=count.Long("like"),["status"]=count.Long("like")==1},["favorite"]=new JsonObject{["count"]=count.Long("favorite"),["status"]=info.Bool("favorite")}};
            var legacyParagraphs=data["opus"]?["content"]?["paragraphs"].Items().Select(x=>new ArticleBlock(x)).ToList()??[];var ops=legacyParagraphs.Count==0&&data.Long("type")==3;
            if(ops)legacyParagraphs=ArticleOperations(data["ops"]);
            return new(id,data.Str("title",info.Str("title")),data["author"].Str("name"),Json.ImageUrl(data["author"].Str("face")),data["author"].Long("mid"),data.Long("publish_time") is >0 and var timestamp?DateTimeOffset.FromUnixTimeSeconds(timestamp).ToLocalTime().ToString("yyyy年MM月dd日 HH:mm"):"",long.Parse(id),12,data.Str("dyn_id_str"),legacyParagraphs,stats,ops?"":data.Str("content"),IsLegacy:true,ShowHeader:!ops);
        }
        var root=await GetAsync("/x/polymer/web-dynamic/v1/opus/detail",new(){["timezone_offset"]="-480",["features"]=OpusFeatures,["id"]=id},wbi:true,ct:ct);
        if(root["fallback"].Str("id") is {Length:>0} fallback)return await ArticleAsync(fallback,true,ct);
        var item=root["item"];var modules=item?["modules"].Items().ToList()??[];
        JsonNode? Module(string key)=>modules.FirstOrDefault(x=>x[key] is not null)?[key];
        var author=Module("module_author");var paragraphs=Module("module_content")?["paragraphs"].Items().Select(x=>new ArticleBlock(x)).ToList()??[];
        return new(id,Module("module_title").Str("text"),author.Str("name"),Json.ImageUrl(author.Str("face")),author.Long("mid"),author.Str("pub_time"),item?["basic"].Long("comment_id_str")??0,(int)(item?["basic"].Long("comment_type",12)??12),item.Str("id_str"),paragraphs,Module("module_stat")??new JsonObject(),Blocked:Module("module_blocked").Str("hint_message"));
    }
    public Task<JsonNode> TopicTopAsync(string id,CancellationToken ct=default)=>GetAsync("https://app.bilibili.com/x/topic/web/details/top",new(){["topic_id"]=id,["source"]="Web"},role:2,ct:ct);
    // article/widgets/article_ops.dart::build: legacy insert strings and cover-card operations.
    private static List<ArticleBlock> ArticleOperations(JsonNode? data)
    {
        var blocks=new List<ArticleBlock>();foreach(var operation in data.Items())
        {
            if(operation["insert"] is JsonValue text&&text.TryGetValue<string>(out var words)){blocks.Add(new(new JsonObject{["para_type"]=1,["text"]=new JsonObject{["nodes"]=new JsonArray(new JsonObject{["word"]=new JsonObject{["words"]=words}})}}));continue;}
            if(operation["insert"] is not JsonObject inserted)continue;var pair=inserted.FirstOrDefault(x=>x.Key.EndsWith("-card",StringComparison.Ordinal));var card=pair.Value;if(card is null)continue;var id=card.Str("id");var url=pair.Key switch{"article-card"=>"https://www.bilibili.com/read/"+id,"video-card"=>"https://www.bilibili.com/video/"+id,"live-card"=>"https://live.bilibili.com/"+id,_=>card.Str("jump_url")};
            blocks.Add(new(new JsonObject{["para_type"]=6,["link_card"]=new JsonObject{["card"]=new JsonObject{["type"]="LINK_CARD_TYPE_COMMON",["common"]=new JsonObject{["cover"]=Json.ImageUrl(card.Str("url")),["title"]=card.Str("alt",id),["jump_url"]=url}}}}));
        }
        return blocks;
    }
    public async Task<TopicPage> TopicFeedAsync(string id,string offset,int sort,CancellationToken ct=default,bool folded=false)
    {
        var query=new Dictionary<string,string>{["topic_id"]=id,["sort_by"]=sort.ToString(),["source"]="Web"};if(!folded){query["offset"]=offset;query["page_size"]="20";query["features"]=TopicFeatures;}
        var data=await GetAsync(folded?"/x/topic/web/details/fold":"/x/polymer/web-dynamic/v1/feed/topic",query,role:folded?0:2,ct:ct);var list=data["topic_card_list"];var entries=new List<DynamicEntry>();
        foreach(var entry in list?["items"].Items()??[])
        {
            if(entry["fold_card_item"] is {} fold){entries.Add(new("","",fold.Str("fold_desc"),"",null,"","",Fold:fold.Str("fold_desc","展开折叠动态")));continue;}
            if(entry["dynamic_card_item"] is {} dynamic)entries.Add(DynamicEntry.From(dynamic));
        }
        var config=list?["topic_sort_by_conf"];return new(entries,list.Str("offset"),list?["has_more"]?.GetValue<bool>()==true,config?["all_sort_by"].Items().Select(x=>new PgcOption(x.Str("sort_name"),x.Str("sort_by"))).ToList()??[],(int)config.Long("show_sort_by",sort));
    }
}
