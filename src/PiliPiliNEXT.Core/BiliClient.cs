using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using System.Xml;
using System.Xml.Linq;

namespace PiliPiliNEXT.Core;

public sealed partial class BiliClient : IDisposable
{
    private readonly HttpClient _http;
    private readonly BackupDocument _backup;
    private readonly SemaphoreSlim _wbiLock = new(1, 1);
    private string? _wbiKey;
    private DateTimeOffset _wbiExpires;
    private string _guestCookie = "";
    public bool Incognito { get; set; }
    private static readonly int[] MixinTable = [46,47,18,2,53,8,23,32,15,50,10,31,58,3,45,35,27,43,5,49,33,9,42,19,29,28,14,39,12,38,41,13,37,48,7,16,24,55,40,61,26,17,0,1,60,51,30,4,22,25,54,21,56,59,6,63,57,62,11,36,20,34,44,52];
    public BiliClient(BackupDocument backup,HttpMessageHandler? handler=null)
    {
        _backup = backup;
        _http = new(handler??new SocketsHttpHandler { AutomaticDecompression = DecompressionMethods.All, UseCookies = false, PooledConnectionLifetime = TimeSpan.FromMinutes(10), MaxConnectionsPerServer = 6 }) { Timeout = TimeSpan.FromSeconds(25) };
        _http.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36");
        _http.DefaultRequestHeaders.Referrer = new("https://www.bilibili.com/");
    }
    public async Task InitializeAsync(CancellationToken ct)
    {
        if (_backup.Mid() != "0") return;
        var spi = await GetAsync("https://api.bilibili.com/x/frontend/finger/spi", ct: ct);
        _guestCookie = $"buvid3={spi.Str("b_3")}; buvid4={spi.Str("b_4")}";
    }
    public Task<JsonNode> NavAsync(CancellationToken ct = default) => GetAsync("/x/web-interface/nav", ct: ct);
    public async Task<JsonNode> GetAsync(string path, Dictionary<string,string>? query = null, int role = 0, bool wbi = false, CancellationToken ct = default,Dictionary<string,string>? headers=null)
    {
        var values = query is null ? new Dictionary<string,string>() : new(query);
        if (wbi) { var key = await GetWbiKeyAsync(ct); values = Sign(values, key, DateTimeOffset.UtcNow.ToUnixTimeSeconds()); }
        var url = (path.StartsWith("https://") ? path : "https://api.bilibili.com" + path) + (values.Count > 0 ? "?" + Query(values) : "");
        var retryCount=(int)Math.Clamp(_backup.Number("retryCount",2),0,5);var retryDelay=Math.Clamp(_backup.Number("retryDelay",500),0,5000);
        for(var attempt=0;;attempt++)
        {
        try
        {
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        if(_backup.Bool("enableHttp2")){request.Version=HttpVersion.Version20;request.VersionPolicy=HttpVersionPolicy.RequestVersionOrLower;}
        if(headers is not null)foreach(var (key,value) in headers){request.Headers.Remove(key);request.Headers.TryAddWithoutValidation(key,value);}
        AddCookie(request, role);
        if(path.Contains("/app-interface/",StringComparison.Ordinal))
        {
            request.Headers.UserAgent.Clear();request.Headers.TryAddWithoutValidation("User-Agent","Mozilla/5.0 BiliDroid/8.43.0 (bbcallen@gmail.com)");
            request.Headers.TryAddWithoutValidation("buvid",_backup.AccountFor(role).Str("buvid"));
            request.Headers.TryAddWithoutValidation("app-key","android");request.Headers.TryAddWithoutValidation("env","prod");
        }
        using var response = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct);
        response.EnsureSuccessStatusCode();
        var root = JsonNode.Parse(await response.Content.ReadAsStreamAsync(ct)) ?? throw new FormatException("服务器返回了空数据。");
        var code = root.Long("code");
        if (code != 0) { if (code == -403) _wbiExpires = default; throw new BiliApiException((int)code, root.Str("message", root.Str("msg", "请求失败"))); }
        return root["data"] ?? root["result"] ?? root;
        }
        catch(HttpRequestException ex) when(attempt<retryCount&&!ct.IsCancellationRequested&&(ex.StatusCode is null||(int)ex.StatusCode.Value>=500||ex.StatusCode==HttpStatusCode.TooManyRequests))
        {await Task.Delay(TimeSpan.FromMilliseconds(retryDelay*(attempt+1)),ct);}
        catch(OperationCanceledException) when(attempt<retryCount&&!ct.IsCancellationRequested)
        {await Task.Delay(TimeSpan.FromMilliseconds(retryDelay*(attempt+1)),ct);}
        }
    }
    public async Task<JsonNode> PostAsync(string path, Dictionary<string,string> data, int role = 0, CancellationToken ct = default,bool appSign=false)
    {
        if (_backup.Mid(role) == "0") throw new InvalidOperationException("请先登录。");
        var values = new Dictionary<string,string>(data) { ["csrf"] = _backup.Csrf(role), ["csrf_token"] = _backup.Csrf(role) };
        if(appSign)
        {
            values.Remove("csrf_token");values["appkey"]="dfca71928277209b";values["ts"]=DateTimeOffset.UtcNow.ToUnixTimeSeconds().ToString();
            values["sign"]=Convert.ToHexStringLower(MD5.HashData(Encoding.UTF8.GetBytes(Query(values.OrderBy(x=>x.Key,StringComparer.Ordinal))+"b5475a8825547a4fc26c7d518eaaa02e")));
        }
        using var request = new HttpRequestMessage(HttpMethod.Post, path.StartsWith("https://") ? path : "https://api.bilibili.com" + path) { Content = new FormUrlEncodedContent(values) };
        AddCookie(request, role);
        using var response = await _http.SendAsync(request, ct); response.EnsureSuccessStatusCode();
        var root = JsonNode.Parse(await response.Content.ReadAsStringAsync(ct))!;
        if (root.Long("code") != 0) throw new BiliApiException((int)root.Long("code"), root.Str("message", "操作失败"));
        return root["data"] ?? root["result"] ?? root;
    }
    private void AddCookie(HttpRequestMessage request, int role)
    {
        var cookies = _backup.CookieHeader(role);
        request.Headers.TryAddWithoutValidation("Cookie", string.IsNullOrEmpty(cookies) ? _guestCookie : cookies);
    }
    private async Task<string> GetWbiKeyAsync(CancellationToken ct)
    {
        if (_wbiKey != null && _wbiExpires > DateTimeOffset.UtcNow) return _wbiKey;
        await _wbiLock.WaitAsync(ct);
        try
        {
            if (_wbiKey != null && _wbiExpires > DateTimeOffset.UtcNow) return _wbiKey;
            var nav = await NavAsync(ct);
            static string Key(string url) => Path.GetFileNameWithoutExtension(new Uri(url).AbsolutePath);
            var keys = Key(nav["wbi_img"].Str("img_url")) + Key(nav["wbi_img"].Str("sub_url"));
            if(keys.Length<64)throw new FormatException("服务器返回的签名密钥不完整。");
            _wbiKey = string.Concat(MixinTable.Take(32).Select(i => keys[i]));
            _wbiExpires = DateTimeOffset.UtcNow.AddHours(6); return _wbiKey;
        }
        finally { _wbiLock.Release(); }
    }
    public static Dictionary<string,string> Sign(Dictionary<string,string> query, string key, long timestamp)
    {
        var values = query.ToDictionary(x => x.Key, x => string.Concat(x.Value.Where(c => !"!'()*".Contains(c))));
        values["wts"] = timestamp.ToString();
        values["w_rid"] = Convert.ToHexStringLower(MD5.HashData(Encoding.UTF8.GetBytes(Query(values.OrderBy(x => x.Key, StringComparer.Ordinal)) + key)));
        return values;
    }
    public static string Query(IEnumerable<KeyValuePair<string,string>> values) => string.Join("&", values.Select(x => Uri.EscapeDataString(x.Key) + "=" + Uri.EscapeDataString(x.Value)));
    public async Task<List<VideoCard>> FeedAsync(string kind, int page, string keyword, CancellationToken ct)
    {
        JsonNode data;
        switch (kind)
        {
            case "推荐":
                if(_backup.Bool("appRcmd",true))return await AppRecommendationsAsync(page,ct);
                var filter=new RecommendationFilter(_backup);
                data = await GetAsync("/x/web-interface/wbi/index/top/feed/rcmd", new() { ["ps"] = "24", ["fresh_idx"] = page.ToString(), ["fresh_type"] = "4", ["version"] = "1", ["feed_version"] = "V8", ["homepage_ver"] = "1", ["brush"] = page.ToString() }, role:2, wbi:true, ct:ct);
                return data["item"].Items().Where(x => x.Str("bvid").Length > 0 && x.Str("goto") == "av"&&ReplyBlockedMids?.Contains(x["owner"].Long("mid"))!=true&&!filter.Remove(x)).Select(VideoCard.From).ToList();
            case "搜索":
                data = await GetAsync("/x/web-interface/wbi/search/type", new() { ["search_type"] = "video", ["keyword"] = keyword, ["page"] = page.ToString(), ["page_size"] = "30" }, role:Incognito?-1:2,wbi:true, ct:ct);
                return data["result"].Items().Select(VideoCard.From).ToList();
            case "直播":
                var liveQuery=new Dictionary<string,string>{["channel"]="master",["actionKey"]="appkey",["build"]="8430300",["version"]="8.43.0",["c_locale"]="zh_CN",["device"]="android",["device_name"]="android",["device_type"]="0",["fnval"]="912",["disable_rcmd"]="0",["https_url_req"]="1",["mobi_app"]="android",["network"]="wifi",["page"]=page.ToString(),["platform"]="android",["s_locale"]="zh_CN",["scale"]="2",["statistics"]="{\"appId\":1,\"platform\":3,\"version\":\"8.43.0\",\"abtest\":\"\"}"};
                if(_backup.AccountFor(2)?.Str("accessKey") is {Length:>0} access)liveQuery["access_key"]=access;
                if(_backup.Mid(2)!="0")liveQuery["relation_page"]="1";
                // lib/utils/app_sign.dart and common/constants.dart (public upstream client constants).
                liveQuery["appkey"]="dfca71928277209b";liveQuery["ts"]=DateTimeOffset.UtcNow.ToUnixTimeSeconds().ToString();
                liveQuery["sign"]=Convert.ToHexStringLower(MD5.HashData(Encoding.UTF8.GetBytes(Query(liveQuery.OrderBy(x=>x.Key,StringComparer.Ordinal))+"b5475a8825547a4fc26c7d518eaaa02e")));
                data=await GetAsync("https://api.live.bilibili.com/xlive/app-interface/v2/index/feed",liveQuery,role:2,ct:ct);
                return data["card_list"].Items().Select(x=>x["card_data"]?["small_card_v1"]).OfType<JsonNode>().Select(x=>new VideoCard("",0,x.Str("title"),Json.ImageUrl(x.Str("system_cover",x.Str("cover"))),x.Str("uname"),x.Long("uid"),x.Str("area_name"),x["watched_show"].Str("text_small"),RoomId:x.Long("roomid",x.Long("id")))).ToList();
            case "番剧": case "影视":
                data=await GetAsync("/pgc/season/index/result",new(){["st"]=kind=="番剧"?"1":"2",["order"]="3",["season_version"]="-1",["spoken_language_type"]="-1",["area"]="-1",["is_finish"]="-1",["copyright"]="-1",["season_status"]="-1",["season_month"]="-1",["year"]="-1",["style_id"]="-1",["sort"]="0",["season_type"]=kind=="番剧"?"1":"2",["pagesize"]="20",["type"]="1",["page"]=page.ToString()},role:2,ct:ct);
                return data["list"].Items().Select(x=>new VideoCard("",0,x.Str("title"),Json.ImageUrl(x.Str("cover")),x.Str("index_show"),0,x.Str("badge"),x["stat"].Str("view"),SeasonId:x.Long("season_id"))).ToList();
            case "排行榜":
                if (page > 1) return [];
                data = await GetAsync("/x/web-interface/ranking/v2", new() { ["rid"] = "0", ["type"] = "all" }, ct:ct);
                return data["list"].Items().Select(VideoCard.From).ToList();
            case "历史记录":
                data = await GetAsync("/x/web-interface/history/cursor", new() { ["ps"] = "30", ["type"] = "archive", ["max"] = "0" }, role:HistoryRole,ct:ct);
                return data["list"].Items().Where(x => x["history"].Str("business") == "archive").Select(VideoCard.From).ToList();
            case "稍后再看":
                if (page > 1) return [];
                data = await GetAsync("/x/v2/history/toview/web", ct:ct);
                return data["list"].Items().Select(VideoCard.From).ToList();
            default:
                data = await GetAsync("/x/web-interface/popular", new() { ["pn"] = page.ToString(), ["ps"] = "20" },role:2, ct:ct);
                return data["list"].Items().Select(VideoCard.From).ToList();
        }
    }
    public async Task<VideoDetails> DetailsAsync(VideoCard card, CancellationToken ct)
    {
        if(card.CourseId>0)
        {
            var course=await GetAsync("/pugv/view/web/season",new(){["season_id"]=card.CourseId.ToString()},role:1,ct:ct);
            var parts=course["episodes"].Items().Select((x,i)=>new VideoPart(x.Long("cid"),x.Str("title"),i+1,x.Long("aid"),x.Str("bvid"),x.Long("ep_id",x.Long("id")))).ToList();
            var first=parts.FirstOrDefault(x=>x.EpisodeId==card.EpisodeId)??parts.FirstOrDefault()??throw new InvalidOperationException("没有可播放的课程。");
            return new(card with{Title=course.Str("title",card.Title),Bvid=first.Bvid,Aid=first.Aid,Cid=first.Cid,Owner=course["up_info"].Str("uname"),Mid=course["up_info"].Long("mid")},course.Str("subtitle",course.Str("evaluate")),parts,course);
        }
        if(card.SeasonId>0||card.EpisodeId>0)
        {
            var season=await GetAsync("/pgc/view/web/season",new(){[card.EpisodeId>0?"ep_id":"season_id"]=(card.EpisodeId>0?card.EpisodeId:card.SeasonId).ToString()},role:1,ct:ct);
            var episodes=season["episodes"].Items().Select((x,i)=>new VideoPart(x.Long("cid"),x.Str("share_copy",x.Str("long_title",x.Str("title"))),i+1,x.Long("aid"),x.Str("bvid"),x.Long("id"))).ToList();
            var first=episodes.FirstOrDefault(x=>x.EpisodeId==card.EpisodeId)??episodes.FirstOrDefault()??throw new InvalidOperationException("没有可播放的剧集。");
            return new(card with{Bvid=first.Bvid,Aid=first.Aid,Cid=first.Cid},season.Str("evaluate"),episodes,season);
        }
        var data = await GetAsync("/x/web-interface/view", new() { [card.Bvid.Length > 0 ? "bvid" : "aid"] = card.Bvid.Length > 0 ? card.Bvid : card.Aid.ToString() }, role:1, ct:ct);
        return new(VideoCard.From(data), data.Str("desc"), data["pages"].Items().Select(x => new VideoPart(x.Long("cid"), x.Str("part"), (int)x.Long("page"))).ToList(), data);
    }
    public async Task<StreamSource> PlayAsync(VideoDetails details, long cid, int quality, CancellationToken ct,int? audioQuality=null)
    {
        var episode=details.Parts.FirstOrDefault(x=>x.Cid==cid);
        var query=new Dictionary<string,string>{["bvid"]=episode?.Bvid is {Length:>0} bv?bv:details.Card.Bvid,["cid"]=cid.ToString(),["qn"]=quality.ToString(),["fnval"]="4048",["fourk"]="1",["fnver"]="0"};
        if(episode?.EpisodeId>0)query["ep_id"]=episode.EpisodeId.ToString();
        JsonNode data;
        if(details.Card.CourseId>0)
        {
            query["avid"]=(episode?.Aid??details.Card.Aid).ToString();query["season_id"]=details.Card.CourseId.ToString();query["biz_type"]="pugv";query["scene"]="normal";query["from_client"]="BROWSER";query["drm_tech_type"]="0";query["app_id"]="100";
            data=UnwrapOgv(await GetAsync("/ogv/player/playview",query,role:3,wbi:true,ct:ct));
        }
        else data=await GetAsync(episode?.EpisodeId>0?"/pgc/player/web/v2/playurl":"/x/player/wbi/playurl",query,role:3,wbi:episode?.EpisodeId is not >0,ct:ct);
        var clips=SponsorBlock.Decode(data["clip_info_list"]??data["clipInfoList"],_backup,true);
        var ids = data["accept_quality"].Items().Select(x => int.TryParse(x.ToString(), out var n) ? n : 0).ToList();
        var names = data["accept_description"].Items().Select(x => x.ToString()).ToList();
        var qualities = ids.Select((id, i) => (id, i < names.Count ? names[i] : id.ToString())).ToList();
        if (data["dash"] is JsonNode dash)
        {
            var videos = dash["video"].Items().ToList();
            var chosen = SourceSettings.SelectVideo(videos,quality,_backup)??throw new InvalidOperationException("没有可播放的视频流。");
            var availableAudio=dash["audio"].Items().Concat(dash["dolby"]?["audio"].Items()??[]).ToList();
            if(dash["flac"]?["audio"] is JsonObject lossless)availableAudio.Add(lossless);
            var audio=SourceSettings.SelectAudio(availableAudio,audioQuality??(int)_backup.Number("defaultAudioQa",30251));
            return new(chosen.Str("baseUrl", chosen.Str("base_url")), audio?.Str("baseUrl", audio.Str("base_url")), details.Card.Title, (int)chosen.Long("id"), chosen.Str("codecs"), qualities, true, BuildManifest(chosen, audio, dash.Double("duration", details.Raw.Double("duration"))),clips);
        }
        var direct = data["durl"].Items().FirstOrDefault() ?? throw new InvalidOperationException("没有可播放的视频流。");
        return new(direct.Str("url"), null, details.Card.Title, (int)data.Long("quality"), "", qualities, false,SponsorClips:clips);
    }
    public async Task<List<Comment>> CommentsAsync(long aid, int page, CancellationToken ct,int type=1)
    {
        var data = await GetAsync("/x/v2/reply", new() { ["type"] = type.ToString(), ["oid"] = aid.ToString(), ["pn"] = page.ToString(), ["ps"] = "20", ["sort"] = "2" }, role:1,ct:ct);
        return data["replies"].Items().Select(x => new Comment(x.Long("rpid"), x["member"].Str("uname"), x["content"].Str("message"), $"{Json.Count(x.Long("like"))} 赞 · {DateTimeOffset.FromUnixTimeSeconds(x.Long("ctime")).LocalDateTime:MM-dd HH:mm}")).ToList();
    }
    public async Task<List<Danmaku>> DanmakuAsync(long cid, CancellationToken ct)
    {
        using var req = new HttpRequestMessage(HttpMethod.Get, $"https://comment.bilibili.com/{cid}.xml"); AddCookie(req, 3);
        using var res = await _http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct); res.EnsureSuccessStatusCode();
        await using var stream = await res.Content.ReadAsStreamAsync(ct);
        using var reader = XmlReader.Create(stream, new() { Async = true, DtdProcessing = DtdProcessing.Prohibit, MaxCharactersInDocument = 16 * 1024 * 1024 });
        var doc = await XDocument.LoadAsync(reader, LoadOptions.None, ct);
        var result = new List<Danmaku>();
        foreach (var e in doc.Descendants("d"))
        {
            var p = e.Attribute("p")?.Value.Split(',');
            if (p is { Length: >= 4 } && double.TryParse(p[0], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var time) && int.TryParse(p[1], out var mode) && uint.TryParse(p[3], out var color))
                result.Add(new(time, mode, color, e.Value));
        }
        return result.OrderBy(x => x.Time).ToList();
    }
    public async Task<QrSession> CreateQrAsync(CancellationToken ct)
    {
        var data = await GetAsync("https://passport.bilibili.com/x/passport-login/web/qrcode/generate", ct:ct);
        return new(data.Str("qrcode_key"), data.Str("url"));
    }
    public Task<JsonNode> PollQrAsync(string key, CancellationToken ct) => GetAsync("https://passport.bilibili.com/x/passport-login/web/qrcode/poll", new() { ["qrcode_key"] = key }, ct:ct);
    public void SaveQrAccount(JsonNode result)
    {
        var uri = new Uri(result.Str("url"));
        var cookies = new JsonObject();
        foreach (var part in uri.Query.TrimStart('?').Split('&'))
        {
            var pair = part.Split('=', 2);
            if (pair.Length == 2 && pair[0] is "SESSDATA" or "bili_jct" or "DedeUserID" or "DedeUserID__ckMd5" or "sid") cookies[pair[0]] = Uri.UnescapeDataString(pair[1]);
        }
        var id = cookies["DedeUserID"]?.ToString() ?? throw new FormatException("登录响应缺少用户 ID。");
        var account = new JsonObject { ["cookies"] = cookies, ["accessKey"] = null, ["refresh"] = result.Str("refresh_token"), ["buvid"] = "", ["type"] = new JsonArray(0, 1, 2, 3) };
        _backup.ImportAccounts(new JsonObject { [id] = account }.ToJsonString());
    }
    public async Task<JsonNode> RelatedAsync(string bvid,CancellationToken ct)
    {
        var data=await GetAsync("/x/web-interface/archive/related",new(){["bvid"]=bvid},role:2,ct:ct);
        return NormalizeRelated(data,_backup,ReplyBlockedMids);
    }
    public static JsonArray NormalizeRelated(JsonNode? data,BackupDocument backup,IReadOnlySet<long>? blocked=null)
    {
        var rows=data as JsonArray??(data as JsonObject)?["Related"] as JsonArray??(data as JsonObject)?["related"] as JsonArray??(data as JsonObject)?["list"] as JsonArray;
        if(rows is null)return new();
        var filter=backup.Bool("applyFilterToRelatedVideos",true)?new RecommendationFilter(backup):null;
        var result=new JsonArray();
        foreach(var row in rows.OfType<JsonObject>())
        {
            var archive=row["archive"] as JsonObject??row;
            if(archive.Long("aid",archive.Long("id"))<=0&&archive.Str("bvid").Length==0)continue;
            if(blocked?.Contains(archive["owner"].Long("mid"))==true)continue;
            if(filter?.Remove(archive,true)==true)continue;
            result.Add(row.DeepClone());
        }
        return result;
    }
    public static List<VideoCard> DecodeRelatedCards(JsonNode? data)
    {
        var result=new List<VideoCard>();var seen=new HashSet<string>();
        foreach(var row in data.Items().OfType<JsonObject>())
        {
            try
            {
                var card=VideoCard.From(row);
                if(card.Aid<=0&&card.Bvid.Length==0)continue;
                var key=card.Aid>0?"av"+card.Aid:card.Bvid;
                if(seen.Add(key))result.Add(card);
            }
            catch(InvalidOperationException){}catch(ArgumentOutOfRangeException){}
        }
        return result;
    }
    public static string BuildManifest(JsonNode video, JsonNode? audio, double duration)
    {
        XNamespace ns = "urn:mpeg:dash:schema:mpd:2011";
        XElement Track(JsonNode n, bool isAudio)
        {
            var segment = n["SegmentBase"] ?? n["segment_base"];
            return new(ns + "AdaptationSet", new XAttribute("mimeType", isAudio ? "audio/mp4" : "video/mp4"), new XAttribute("contentType", isAudio ? "audio" : "video"), new XAttribute("segmentAlignment", "true"),
                new XElement(ns + "Representation", new XAttribute("id", isAudio ? "a" : "v"), new XAttribute("codecs", n.Str("codecs")), new XAttribute("bandwidth", n.Long("bandwidth")),
                    isAudio ? new XAttribute("audioSamplingRate", "48000") : new XAttribute("width", n.Long("width")),
                    isAudio ? null : new XAttribute("height", n.Long("height")),
                    new XElement(ns + "BaseURL", n.Str("baseUrl", n.Str("base_url"))),
                    new XElement(ns + "SegmentBase", new XAttribute("indexRange", segment.Str("indexRange", segment.Str("index_range"))),
                        new XElement(ns + "Initialization", new XAttribute("range", segment.Str("Initialization", segment.Str("initialization")))))));
        }
        return new XDocument(new XElement(ns + "MPD", new XAttribute("type", "static"), new XAttribute("profiles", "urn:mpeg:dash:profile:isoff-on-demand:2011"),
            new XAttribute("minBufferTime", "PT1.5S"), new XAttribute("mediaPresentationDuration", XmlConvert.ToString(TimeSpan.FromSeconds(duration))),
            new XElement(ns + "Period", new XAttribute("start", "PT0S"), Track(video, false), audio is null ? null : Track(audio, true)))).ToString();
    }
    public Task<JsonNode> FavoriteFoldersAsync(CancellationToken ct) => GetAsync("/x/v3/fav/folder/created/list-all", new() { ["up_mid"] = _backup.Mid() }, ct:ct);
    public Task<JsonNode> FavoriteFolderPageAsync(int page,CancellationToken ct)=>GetAsync("/x/v3/fav/folder/created/list",new(){["up_mid"]=_backup.Mid(),["pn"]=page.ToString(),["ps"]="20"},ct:ct);
    public Task<JsonNode> FavoriteItemsAsync(long folder, int page, CancellationToken ct) => GetAsync("/x/v3/fav/resource/list", new() { ["media_id"] = folder.ToString(), ["pn"] = page.ToString(), ["ps"] = "30", ["order"] = "mtime", ["platform"] = "web" }, ct:ct);
    public Task<JsonNode> DynamicsAsync(string offset, CancellationToken ct) => GetAsync("/x/polymer/web-dynamic/v1/feed/all", new() { ["type"] = "all", ["offset"] = offset, ["features"] = "itemOpusStyle" }, ct:ct);
    public Task<JsonNode> FollowingsAsync(int page, CancellationToken ct) => GetAsync("/x/relation/followings", new() { ["vmid"] = _backup.Mid(), ["pn"] = page.ToString(), ["ps"] = "50" }, ct:ct);
    public Task<JsonNode> ProfileAsync(long mid, CancellationToken ct) => GetAsync("/x/space/wbi/acc/info", new() { ["mid"] = mid.ToString() }, wbi:true, ct:ct);
    public Task<JsonNode> UserVideosAsync(long mid, int page, CancellationToken ct) => GetAsync("/x/space/wbi/arc/search", new() { ["mid"] = mid.ToString(), ["pn"] = page.ToString(), ["ps"] = "30", ["order"] = "pubdate" }, wbi:true, ct:ct);
    public async Task<StreamSource> LiveStreamAsync(long roomId,CancellationToken ct)
    {
        var data=await GetAsync("https://api.live.bilibili.com/xlive/web-room/v2/index/getRoomPlayInfo",new(){["room_id"]=roomId.ToString(),["protocol"]="0,1",["format"]="0,1,2",["codec"]="0,1",["qn"]=((int)_backup.Number("liveQuality",10000)).ToString(),["platform"]="web",["ptype"]="8",["web_location"]="444.8"},ct:ct);
        var formats=data["playurl_info"]?["playurl"]?["stream"].Items().Where(x=>x.Str("protocol_name")=="http_hls").SelectMany(x=>x["format"].Items())??[];
        var codec=formats.SelectMany(x=>x["codec"].Items()).FirstOrDefault(x=>x.Str("codec_name")=="avc")??throw new InvalidOperationException("直播间暂未开播或没有可用的 HLS 流。");
        var host=codec["url_info"].Items().First();
        return new(host.Str("host")+codec.Str("base_url")+host.Str("extra"),null,"",(int)codec.Long("current_qn"),"avc",[],false);
    }
    public void Dispose() { _http.Dispose(); _wbiLock.Dispose(); }
}
