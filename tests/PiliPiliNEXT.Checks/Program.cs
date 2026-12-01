using System.Text.Json.Nodes;
using PiliPiliNEXT.Core;

var failures = 0;
failures += await LibraryChecks.RunAsync();
failures += await QueueChecks.RunAsync();
failures += await FolderChecks.RunAsync();
failures += GestureChecks.Run();
failures += SettingsChecks.Run();
CheckSearchPreferences();
void CheckSearchPreferences()
{
    var words=SearchPreferences.AddHistory(new[]{"旧","新","旧"}," 新 ");
    if(!words.SequenceEqual(new[]{"新","旧"})){Console.WriteLine("FAIL search history deduplication");failures++;}else Console.WriteLine("PASS search history deduplication");
    var response=JsonNode.Parse("""{"result":{"tag":[{"value":"测试"},{"value":"测试"},{"value":"另一条"}]}}""");
    if(!SearchPreferences.DecodeSuggestions(response).SequenceEqual(new[]{"测试","另一条"})){Console.WriteLine("FAIL source suggestion decoder");failures++;}else Console.WriteLine("PASS source suggestion decoder");
}
failures += await DanmakuChecks.RunAsync();
failures += await PopularChecks.RunAsync();
failures += await RankingChecks.RunAsync();
failures += await PgcChecks.RunAsync();
failures += await CommunityChecks.RunAsync();
failures += await DynamicChecks.RunAsync();
failures += await DynamicActionChecks.RunAsync();
failures += ContentRouteChecks.Run();
failures += await ReplyChecks.RunAsync();
failures += StoreChecks.Run();
failures += ParityChecks.Run();
failures += await SourceUserListChecks.RunAsync();
failures += await OfflineTransferChecks.RunAsync();
failures += VideoTimelineChecks.Run();
failures += LiveChecks.Run();
void Check(bool condition, string name) { Console.WriteLine($"{(condition ? "PASS" : "FAIL")} {name}"); if (!condition) failures++; }
var backup=new BackupDocument();
const string settings="""{"setting":{"themeMode":1,"unknownFutureKey":{"nested":[1,true,null,"中文"]}},"video":{"speedsList":[0.5,1,2],"unknown":"preserve"},"futureRoot":{"version":9}}""";
backup.ImportSettings(settings);
Check(JsonNode.DeepEquals(JsonNode.Parse(settings),JsonNode.Parse(backup.ExportSettings())),"settings preserve unknown fields, types and root metadata");
try { backup.ImportSettings("{\"setting\":{}}"); Check(false,"reject malformed settings"); } catch(FormatException) { Check(backup.Number("themeMode")==1,"invalid settings import leaves state intact"); }
const string accounts="""{"123":{"cookies":{"DedeUserID":"123","SESSDATA":"test-only","bili_jct":"csrf-test"},"accessKey":"fixture","refresh":"refresh-test","type":[0,1,2],"buvid":"fixture","future":{"nested":true}}}""";
backup.ImportAccounts(accounts);
Check(JsonNode.DeepEquals(JsonNode.Parse(accounts),JsonNode.Parse(backup.ExportAccounts())),"accounts preserve cookie strings, tokens, roles, unknown fields");
Check(backup.Mid(1)=="123" && backup.Csrf()=="csrf-test","role-specific session selection");
try { backup.ImportAccounts("""{"456":{"cookies":{"DedeUserID":"789"},"type":[0]}}"""); Check(false,"reject mismatched account id"); } catch(FormatException) { Check(backup.Mid()=="123","invalid accounts import is atomic"); }
backup.ImportAccounts("""{"456":{"cookies":{"DedeUserID":"456"},"type":[0]}}""");
Check(backup.Mid()=="456" && backup.Mid(1)=="123" && backup.Accounts.Count==2,"account import merges and reassigns roles");
var sign=BiliClient.Sign(new(){["foo"]="a!'()*b",["bar"]="中文"},"test",123);
Check(sign["foo"]=="ab" && sign["w_rid"].Length==32 && sign["wts"]=="123","WBI filtering and digest");

var accountArg=Array.IndexOf(args,"--account");
if(accountArg>=0 && accountArg+1<args.Length)
{
    var live=new BackupDocument(); live.ImportAccounts(await File.ReadAllTextAsync(args[accountArg+1]));
    Check(live.Accounts.Count>0,"provided account backup imports");
    // Never print identifiers, usernames, tokens, titles, or response bodies from personal data.
    using var api=new BiliClient(live);
    using var timeout=new CancellationTokenSource(TimeSpan.FromMinutes(2));
    var filterIndex=Array.IndexOf(args,"--read-filter");var readFilter=filterIndex>=0&&filterIndex+1<args.Length?args[filterIndex+1]:null;
    async Task Read(string name,Func<Task<bool>> run)
    {
        if(readFilter is not null&&!name.Contains(readFilter,StringComparison.OrdinalIgnoreCase))return;
        try { Check(await run(),name); }
        catch(BiliApiException e) { Console.WriteLine($"FAIL {name}: API code {e.Code}");failures++; }
        catch(BiliGrpcException e) { Console.WriteLine($"FAIL {name}: gRPC status {e.Status}, API code {e.Code?.ToString()??"none"}");Console.WriteLine("grpc reason categories: "+string.Join(',',new[]{"不支持","权限","不存在","登录","关闭","点赞","动态","隐私","隐藏","可见"}.Where(e.Message.Contains)));failures++; }
        catch(Exception e) { Console.WriteLine($"FAIL {name}: {e.GetType().Name}");failures++; }
    }
    await Read("authenticated main account",async()=> (await api.NavAsync(timeout.Token))["isLogin"]?.GetValue<bool>()==true);
    await Read("authenticated favorite folders",async()=> (await api.FavoriteFoldersAsync(timeout.Token))["list"] is JsonArray);
    await Read("source library folder paging",async()=>{var page=await api.LibraryAsync(new(LibraryKind.Folders),new(),timeout.Token);return page.Entries.All(x=>x.Folder>0)&&page.Next.Page==2;});
    await Read("source library history cursor",async()=>{var page=await api.LibraryAsync(new(LibraryKind.History),new(),timeout.Token);if(page.Entries.Count==0)return !page.HasMore;var next=await api.LibraryAsync(new(LibraryKind.History),page.Next,timeout.Token);return !page.Entries.Select(x=>x.Key).Intersect(next.Entries.Select(x=>x.Key)).Any();});
    await Read("authenticated watch history",async()=> {await api.FeedAsync("历史记录",1,"",timeout.Token);return true;});
    await Read("authenticated watch later",async()=> {await api.FeedAsync("稍后再看",1,"",timeout.Token);return true;});
    await Read("source history paused status",async()=>{await api.HistoryPausedAsync(timeout.Token);return true;});
    await Read("source danmaku block rules",async()=>{await api.DanmakuRulesAsync(timeout.Token);return true;});
    await Read("source watch-later playback queue",async()=>{var list=await api.MediaQueueAsync(new(LibraryKind.Later,long.Parse(live.Mid()),"稍后再看",false),ct:timeout.Token);return list.All(x=>x.Video.Aid>0);});
    await Read("source favorite playback queue",async()=>{var folders=await api.LibraryAsync(new(LibraryKind.Folders),new(),timeout.Token);if(folders.Entries.FirstOrDefault() is not {} folder)return true;var list=await api.MediaQueueAsync(new(LibraryKind.Favorite,folder.Folder,"fixture"),ct:timeout.Token);return list.All(x=>x.Video.Aid>0);});
    await Read("authenticated dynamics",async()=> (await api.DynamicsAsync("",timeout.Token))["items"] is JsonArray);
    await Read("source dynamic feed controller",async()=>{var page=await api.DynamicFeedAsync("all","",ct:timeout.Token);return page.Items.Count>0&&page.Items.All(x=>x.Raw is not null);});
    await Read("source dynamic portal",async()=>{var portal=await api.DynamicPortalAsync(ct:timeout.Token);return portal.Ups.All(x=>x.Mid>0)&&portal.LiveUps.All(x=>x.RoomId>0);});
    await Read("source dynamic reaction services",async()=>{var feed=await api.DynamicFeedAsync("all","",ct:timeout.Token);if(feed.Items.FirstOrDefault(x=>x.Modules?["module_stat"]?["like"].Long("count")>0&&x.Modules?["module_stat"]?["like"].Bool("forbidden")!=true) is not {} item)return false;var likes=await api.DynamicReactionsAsync(item.Id,true,ct:timeout.Token);Check(likes.Items.All(x=>x.Mid>0),"source dynamic like response");var reposts=await api.DynamicReactionsAsync(item.Id,false,ct:timeout.Token);return reposts.Items.All(x=>x.Mid>0&&x.Id.Length>0);});
    if(args.Contains("--probe-reactions"))
    {
        var probeFeed=await api.DynamicFeedAsync("all","",ct:timeout.Token);var probeIndex=0;
        foreach(var item in probeFeed.Items.Take(4))
        {
            probeIndex++;Console.WriteLine($"PROBE row {probeIndex} type={item.Type} hasLikes={item.Modules?["module_stat"]?["like"].Long("count")>0} likeForbidden={item.Modules?["module_stat"]?["like"].Bool("forbidden")}");foreach(var likes in new[]{true,false})try{await api.DynamicReactionsAsync(item.Id,likes,ct:timeout.Token);Console.WriteLine($"PROBE row {probeIndex} {(likes?"likes":"reposts")} success");}catch(BiliGrpcException ex){Console.WriteLine($"PROBE row {probeIndex} {(likes?"likes":"reposts")} status={ex.Status} code={ex.Code} knownMessage={ex.Message.StartsWith("请求失败")}");}
        }
    }
    await Read("authenticated followings",async()=> (await api.FollowingsAsync(1,timeout.Token))["list"] is JsonArray);
    ReplyPage? referenceReplies=null;ReplyPage? referenceChildren=null;
    await Read("source reply main grpc",async()=>{referenceReplies=await api.MainRepliesAsync(170001,ct:timeout.Token);return referenceReplies.Items.Count>0&&referenceReplies.Subject.Count>0&&referenceReplies.Items.All(x=>x.Id>0&&x.Author.Mid>0);});
    await Read("source reply child grpc",async()=>{referenceReplies??=await api.MainRepliesAsync(170001,ct:timeout.Token);var parent=referenceReplies.Items.First(x=>x.ChildCount>0);referenceChildren=await api.ChildRepliesAsync(170001,1,parent.Id,ct:timeout.Token);return referenceChildren.Root?.Id==parent.Id&&referenceChildren.Items.Count>0&&referenceChildren.Items.All(x=>x.Root==parent.Id);});
    await Read("source reply conversation grpc",async()=>{referenceReplies??=await api.MainRepliesAsync(170001,ct:timeout.Token);var parent=referenceReplies.Items.First(x=>x.ChildCount>0);referenceChildren??=await api.ChildRepliesAsync(170001,1,parent.Id,ct:timeout.Token);if(referenceChildren.Items.FirstOrDefault(x=>x.Dialog>0) is not {} child)return true;var conversation=await api.ReplyConversationAsync(170001,1,parent.Id,child.Dialog,ct:timeout.Token);return conversation.Items.All(x=>x.Root==parent.Id);});
    await Read("source live feed parser",async()=>{using var guest=new BiliClient(new());await guest.InitializeAsync(timeout.Token);return (await guest.FeedAsync("直播",1,"",timeout.Token)).Any(x=>x.RoomId>0);});
    await Read("source PGC index",async()=> (await api.FeedAsync("番剧",1,"",timeout.Token)).Any(x=>x.SeasonId>0));
    await Read("source cinema aggregate index",async()=> (await api.PgcHomeRecommendationsAsync(true,1,timeout.Token)).Cards.Any(x=>x.SeasonId>0));
    await Read("source anime timeline",async()=> (await api.PgcTimelineAsync(1,timeout.Token)).Any(x=>x.Today));
    await Read("source anime follow statuses",async()=>{foreach(var status in new[]{1,2,3})await api.PgcFollowsAsync(1,1,status,timeout.Token);return true;});
    await Read("source cinema follow statuses",async()=>{await api.PgcFollowsAsync(2,1,2,timeout.Token);return true;});
    foreach(var favoriteKind in Enum.GetValues<OtherFavoriteKind>())await Read("source favorite category "+favoriteKind,async()=>{await api.OtherFavoritesAsync(favoriteKind,1,timeout.Token);return true;});
    await Read("source weekly issue and playlist",async()=>{var issues=await api.PopularIssuesAsync(timeout.Token);if(issues.Count==0)return false;var page=await api.PopularAsync(false,issues[0].Number,ct:timeout.Token);return page.MediaId>0&&page.Videos.Any(x=>x.Cid>0);});
    await Read("source precious playlist",async()=>{var page=await api.PopularAsync(true,ct:timeout.Token);return page.MediaId>0&&page.Videos.Any(x=>x.Cid>0);});
    await Read("source UGC ranking",async()=> (await api.RankingAsync(RankCategory.All[0],timeout.Token)).Any(x=>x.Aid>0));
    await Read("source PGC ranking routes",async()=> (await api.RankingAsync(RankCategory.All[1],timeout.Token)).Any(x=>x.SeasonId>0||x.EpisodeId>0));
    await Read("recommendations and playback resolver",async()=>
    {
        var cards=await api.FeedAsync("推荐",1,"",timeout.Token);
        if(cards.Count==0) return false;
        var details=await api.DetailsAsync(cards[0],timeout.Token);
        var stream=await api.PlayAsync(details,details.Parts[0].Cid,80,timeout.Token);
        // Recommendations may legitimately be brand new or have comments/danmaku disabled.
        // Exercise non-empty decoders on a fixed public reference rather than personal feed luck.
        var reference=await api.DetailsAsync(new("BV17x411w7KC",170001,"","","",0,"",""),timeout.Token);
        Check((await api.CommentsAsync(reference.Card.Aid,1,timeout.Token)).Count>0,"video comments");
        Check((await api.DanmakuAsync(reference.Parts[0].Cid,timeout.Token)).Count>0,"video danmaku");
        Check((await api.DanmakuSegmentAsync(reference.Parts[0].Cid,1,timeout.Token)).Count>0,"source gRPC danmaku segment");
        return stream.Video.StartsWith("https://") && stream.Manifest?.Contains("SegmentBase")==true;
    });
}
return failures==0?0:1;
