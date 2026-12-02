using System.Text.Json.Nodes;
using System.Globalization;
namespace PiliPiliNEXT.Core;
public sealed record LikePerson(long Mid,string Name,string Avatar,long Time);
public sealed record LikeDetailPage(string Business,string Title,LikePerson[] Users,bool HasMore);
public sealed record BubbleCategory(string Id,string Name);
public sealed record BubbleSort(int Id,string Name);
public sealed record BubblePost(string Id,string Title,string Author,string Time,string Replies,string Views);
public sealed record BubblePage(string Title,BubbleCategory[] Categories,BubbleSort[] Sorts,int CurrentSort,BubblePost[] Posts);
public sealed record MatchSide(string Name,string Logo);
public sealed record MatchDetail(long Id,string Season,string Stage,long Start,int Status,long HomeScore,long AwayScore,long Room,string Playback,MatchSide Home,MatchSide Away);
public sealed record VoteOptionDraft(string Text,string Image="");
public sealed record VoteDraft(string Title,string Description,int Type,int Choices,DateTimeOffset End,VoteOptionDraft[] Options,long? Id=null);
public static class RemainingRoutes
{
    public static LikeDetailPage Likes(JsonNode data)=>new(data["card"].Str("business"),data["card"].Str("title"),data["items"].Items().OfType<JsonObject>().Take(100).Select(x=>new LikePerson(x["user"].Long("mid"),x["user"].Str("nickname"),Json.ImageUrl(x["user"].Str("avatar")),x.Long("like_time"))).Where(x=>x.Mid>0).ToArray(),!data["page"].Bool("is_end"));
    public static BubblePage Bubble(JsonNode data)=>new(data["base_info"]?["tribe_info"].Str("title"),data["category"]?["category_list"].Items().OfType<JsonObject>().Take(64).Select(x=>new BubbleCategory(x.Str("id"),x.Str("name"))).ToArray()??[],data["sort_info"].Bool("show_sort")?data["sort_info"]?["sort_items"].Items().OfType<JsonObject>().Take(32).Select(x=>new BubbleSort((int)x.Long("sort_type"),x.Str("text"))).ToArray()??[]:[],(int)data["sort_info"].Long("cur_sort_type"),data["content"]?["dyn_list"].Items().OfType<JsonObject>().Take(20).Select(x=>new BubblePost(x.Str("dyn_id"),x.Str("title"),x["meta"].Str("author"),x["meta"].Str("time_text"),x["meta"].Str("reply_count"),x["meta"].Str("view_stat"))).Where(x=>long.TryParse(x.Id,out var n)&&n>0).ToArray()??[]);
    public static MatchDetail Match(JsonNode data,long id)
    {
        var c=data["contest"]??throw new FormatException("没有赛事信息");
        MatchSide Side(string key)=>new(c[key].Str("title"),Json.ImageUrl(c[key].Str("logo")));
        return new(id,c["season"].Str("title"),c.Str("game_stage"),c.Long("stime"),(int)c.Long("contest_status"),c.Long("home_score"),c.Long("away_score"),c.Long("live_room"),c.Str("playback"),Side("home_team"),Side("away_team"));
    }
    public static VoteDraft ReadVote(JsonNode data)
    {
        var v=data["vote_info"]??data;var options=v["options"].Items().OfType<JsonObject>().Take(20).Select(x=>new VoteOptionDraft(x.Str("opt_desc"),Json.ImageUrl(x.Str("img_url")))).ToArray();
        var end=v.Long("end_time");if(end<=0||end>=253402300799)throw new FormatException("投票时间无效");
        return new(v.Str("title"),v.Str("desc"),options.FirstOrDefault() is {Image.Length:>0}?1:0,(int)v.Long("choice_cnt",1),DateTimeOffset.FromUnixTimeSeconds(end),options,v.Long("vote_id")>0?v.Long("vote_id"):null);
    }
    public static JsonObject VotePayload(VoteDraft vote,long mid,DateTimeOffset now)
    {
        int Length(string s)=>StringInfo.ParseCombiningCharacters(s).Length;
        if(mid<=0||vote.Type is not (0 or 1)||string.IsNullOrWhiteSpace(vote.Title)||Length(vote.Title)>32||Length(vote.Description)>100||vote.Options.Length is <2 or >20||vote.Choices<1||vote.Choices>vote.Options.Length||vote.End<now.AddMinutes(5)||vote.End>now.AddDays(90)||vote.Options.Any(x=>string.IsNullOrWhiteSpace(x.Text)||Length(x.Text)>20||vote.Type==1&&(!Uri.TryCreate(x.Image,UriKind.Absolute,out var url)||url.Scheme!="https"||url.UserInfo.Length>0)))throw new ArgumentException("请检查投票标题、选项及截止时间（5分钟至90天）");
        var info=new JsonObject{["title"]=vote.Title,["desc"]=vote.Description,["type"]=vote.Type,["choice_cnt"]=vote.Choices,["duration"]=(long)(vote.End-now).TotalSeconds,["options"]=new JsonArray(vote.Options.Select(x=>(JsonNode?)new JsonObject{["opt_desc"]=x.Text,["img_url"]=vote.Type==1?x.Image:""}).ToArray()),["only_fans_level"]=0,["vote_publisher"]=mid};
        if(vote.Id is >0)info["vote_id"]=vote.Id.Value;
        return new(){["vote_info"]=info};
    }
}
public sealed partial class BiliClient
{
    public async Task<LikeDetailPage> LikeDetailAsync(long card,int page,long last,CancellationToken ct)
    {
        if(Incognito||!HasMainAccount)throw new InvalidOperationException("请先登录");
        return RemainingRoutes.Likes(await GetAsync("/x/msgfeed/like_detail",new(){["card_id"]=card.ToString(),["pn"]=page.ToString(),["last_mid"]=last.ToString(),["platform"]="web",["build"]="0",["mobi_app"]="web",["web_location"]="333.40164"},ct:ct));
    }
    public async Task<BubblePage> BubbleAsync(long id,string? category,int? sort,int page,CancellationToken ct)
    {
        var query=new Dictionary<string,string>{{"tribee_id",id.ToString()},{"page_size","20"},{"page_num",page.ToString()},{"web_location","333.40165"},{"x-bili-device-req-json","{\"platform\":\"web\",\"device\":\"pc\",\"spmid\":\"333.40165\"}"}};
        if(!string.IsNullOrEmpty(category))query["category_id"]=category;if(sort.HasValue)query["sort_type"]=sort.Value.ToString();
        return RemainingRoutes.Bubble(await GetAsync("/x/tribee/v1/dyn/all",query,ct:ct));
    }
    public async Task<MatchDetail> MatchDetailAsync(long id,CancellationToken ct)=>RemainingRoutes.Match(await GetAsync("/x/esports/match/info",new(){["cid"]=id.ToString(),["platform"]="2"},ct:ct),id);
    public async Task<string> UploadVoteImageAsync(byte[] bytes,CancellationToken ct)
    {
        var mime=MemberExtras.AvatarType(bytes);if(Incognito||!HasMainAccount||mime.Length==0||_backup.Csrf().Length==0)throw new InvalidOperationException("图片无效或未登录");
        ct.ThrowIfCancellationRequested();using var form=new MultipartFormDataContent();var photo=new ByteArrayContent(bytes);photo.Headers.ContentType=new System.Net.Http.Headers.MediaTypeHeaderValue(mime);form.Add(photo,"file_up","option."+(mime=="image/jpeg"?"jpg":mime["image/".Length..]));form.Add(new StringContent("daily"),"category");form.Add(new StringContent("vote"),"biz");form.Add(new StringContent(_backup.Csrf()),"csrf");
        using var request=new HttpRequestMessage(HttpMethod.Post,"https://api.bilibili.com/x/dynamic/feed/draw/upload_bfs"){Content=form};AddCookie(request,0);using var response=await _http.SendAsync(request,ct);response.EnsureSuccessStatusCode();var root=JsonNode.Parse(await response.Content.ReadAsStringAsync(ct))??throw new FormatException("上传响应为空");if(root.Long("code",-1)!=0)throw new BiliApiException((int)root.Long("code",-1),root.Str("message","图片上传失败"));var url=Json.ImageUrl(root["data"].Str("image_url"));return Uri.TryCreate(url,UriKind.Absolute,out var uri)&&uri.Scheme=="https"&&uri.UserInfo.Length==0?url:throw new FormatException("图片地址无效");
    }
    public async Task<long> SaveVoteAsync(VoteDraft draft,CancellationToken ct)
    {
        if(Incognito||!HasMainAccount||!long.TryParse(_backup.Mid(),out var mid))throw new InvalidOperationException("请先登录");
        var data=await PostJsonAsync(draft.Id is >0?"/x/vote/update":"/x/vote/create",RemainingRoutes.VotePayload(draft,mid,DateTimeOffset.Now),ct);
        var id=data.Long("vote_id");return id>0?id:throw new FormatException("未返回投票ID");
    }
}
