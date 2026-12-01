using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using PiliPiliNEXT.Core;

internal static class CommunityChecks
{
    private sealed class Handler(Func<HttpRequestMessage,CancellationToken,Task<HttpResponseMessage>> send):HttpMessageHandler
    {protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken ct)=>send(request,ct);}
    private static HttpResponseMessage Response(string data,int code=0)=>new(HttpStatusCode.OK){Content=new StringContent("{\"code\":"+code+",\"message\":\"fixture\",\"data\":"+data+"}",Encoding.UTF8,"application/json")};
    public static async Task<int> RunAsync()
    {
        var failures=0;void Check(bool condition,string label){Console.WriteLine((condition?"PASS ":"FAIL ")+label);if(!condition)failures++;}
        var backup=new BackupDocument();backup.ImportAccounts("""{"100":{"cookies":{"DedeUserID":"100","bili_jct":"fixture-main"},"type":[0]},"200":{"cookies":{"DedeUserID":"200"},"type":[1]},"300":{"cookies":{"DedeUserID":"300"},"type":[2]},"400":{"cookies":{"DedeUserID":"400"},"type":[3]}}""");
        var requests=new List<(string Path,string Cookie,string Body,string Media)>();var fail=true;
        using var api=new BiliClient(backup,new Handler(async(req,ct)=>
        {
            requests.Add((req.RequestUri!.PathAndQuery,string.Join("",req.Headers.GetValues("Cookie")),req.Content is null?"":await req.Content.ReadAsStringAsync(ct),req.Content?.Headers.ContentType?.MediaType??""));var path=req.RequestUri.AbsolutePath;
            if(req.Method==HttpMethod.Post)return Response("{}",fail?-400:0);
            if(path.EndsWith("/nav"))return Response("""{"wbi_img":{"img_url":"https://fixture/0123456789abcdef0123456789abcdef.png","sub_url":"https://fixture/fedcba9876543210fedcba9876543210.png"}}""");
            if(path.EndsWith("/feed/fav"))return Response("""{"items":[{"opus_id":"900000000000000001","content":"fixture","cover":{"url":"//fixture/a.jpg"},"author":{"name":"fixture"},"stat":{"like":"3"},"pub_time":"昨天"}],"has_more":false}""");
            if(path.EndsWith("/x/note/list"))return Response("""{"list":[{"note_id":12,"cvid":22,"title":"private","arc":{"pic":"//fixture/n.jpg"},"summary":"summary","message":"message","web_url":"https://www.bilibili.com/read/cv22"}]}""");
            if(path.EndsWith("/list/user"))return Response("""{"list":[{"note_id":13,"cvid":23,"title":"published"}]}""");
            if(path.EndsWith("/fav/list"))return Response("""{"topic_list":{"topic_items":[{"id":31,"name":"topic"}],"page_info":{"total":30}}}""");
            if(path.EndsWith("/favorite/page"))return Response("""{"items":[{"season_id":41,"title":"course","cover":"//fixture/c.jpg","marks":["试学"],"status":"全4课","ctime":"100"}],"page":{"next":false}}""");
            if(path.EndsWith("/opus/detail"))return Response(req.RequestUri.Query.Contains("id=99")?"{\"fallback\":{\"id\":\"123\"}}":"""{"item":{"id_str":"dyn1","basic":{"comment_id_str":"70","comment_type":12},"modules":[{"module_type":"MODULE_TYPE_TITLE","module_title":{"text":"title"}},{"module_type":"MODULE_TYPE_AUTHOR","module_author":{"mid":10,"name":"author"}},{"module_type":"MODULE_TYPE_CONTENT","module_content":{"paragraphs":[{"para_type":1,"text":{"nodes":[{"word":{"words":"fixture","style":{"bold":true}}}]}},{"para_type":2,"pic":{"pics":[{"url":"https://fixture/a.jpg"}]}}]}}]}}""");
            if(path.EndsWith("/article/view"))
            {
                if(req.RequestUri.Query.Contains("id=124"))return Response("""{"opus":{"content":{"paragraphs":[{"para_type":8,"heading":{"nodes":[{"word":{"words":"native heading"}}]}}]}},"content":"ignored fallback"}""");
                if(req.RequestUri.Query.Contains("id=125"))return Response("""{"type":3,"content":"ops","ops":[{"insert":"operation text"},{"insert":{"video-card":{"id":"BV1fixture","url":"https://fixture/cover.jpg","alt":"video"}}}]}""");
                return Response("""{"title":"legacy","content":"<p>fixture</p>","author":{"mid":10},"dyn_id_str":"dyn2"}""");
            }
            if(path.EndsWith("/article/viewinfo"))return Response("""{"favorite":true,"stats":{"favorite":8,"like":1,"reply":2,"share":3}}""");
            if(path.EndsWith("/details/top"))return Response("{\"top_details\":{}}");
            if(path.EndsWith("/feed/topic"))return Response("""{"topic_card_list":{"offset":"next","has_more":true,"topic_sort_by_conf":{"show_sort_by":2,"all_sort_by":[{"sort_name":"最新","sort_by":2}]},"items":[{"dynamic_card_item":{"id_str":"90","modules":{"module_author":{"name":"author","pub_time":"刚刚"},"module_dynamic":{"major":{"opus":{"summary":{"text":"body"},"pics":[{"url":"https://fixture/t.jpg"}]}}}}}},{"fold_card_item":{"fold_desc":"展开"}}]}}""");
            if(path.EndsWith("/pugv/view/web/season"))return Response("""{"title":"course","episodes":[{"aid":1,"cid":2,"ep_id":3,"title":"lesson"}],"up_info":{"mid":4,"uname":"teacher"}}""");
            if(path.EndsWith("/playview"))return Response("""{"video_info":{"quality":80,"accept_quality":[80],"accept_description":["1080P"],"durl":[{"url":"https://fixture/stream"}]}}""");
            return Response("{}");
        }));
        var articles=await api.OtherFavoritesAsync(OtherFavoriteKind.Article,2);Check(articles.Items.Single().Id=="900000000000000001"&&!articles.HasMore&&requests[^1].Path.Contains("page=2")&&requests[^1].Cookie.Contains("DedeUserID=100"),"article favorites preserve long opus string ids, page cursor and main account");
        var notes=await api.OtherFavoritesAsync(OtherFavoriteKind.PrivateNote,1);Check(notes.Items.Single() is {Id:"12",CanRemove:false,Subtitle:"summary",Meta:"message"}&&requests[^1].Path.Contains("csrf=fixture-main"),"unpublished notes retain note id, source labels and source query CSRF");
        var published=await api.OtherFavoritesAsync(OtherFavoriteKind.PublishedNote,1);Check(published.Items.Single().Id=="23"&&requests[^1].Path.Contains("/publish/list/user"),"published notes use cvid and independent source endpoint");
        var topics=await api.OtherFavoritesAsync(OtherFavoriteKind.Topic,1);Check(topics.HasMore&&requests[^1].Path.Contains("page_num=1")&&requests[^1].Path.Contains("page_size=24"),"favorite topics use source page_num, 24 rows and server total");
        var courses=await api.OtherFavoritesAsync(OtherFavoriteKind.Course,1);Check(courses.Items.Single() is {Id:"41",Badge:"试学",Subtitle:"全4课"}&&!courses.HasMore&&requests[^1].Path.Contains("mid=100"),"favorite courses retain badge/status and source next-page flag");
        using var controller=new OtherFavoritesController(api,OtherFavoriteKind.PrivateNote);await controller.LoadAsync(default);controller.Selected.Add("12");try{await controller.RemoveAsync(controller.Items,default);}catch(BiliApiException){}Check(controller.Items.Count==1&&controller.Selected.Contains("12"),"failed note removal retains rows and selected ids");
        fail=false;await controller.RemoveAsync(controller.Items,default);Check(controller.Items.Count==0&&requests[^1].Body.Contains("note_ids=12")&&requests[^1].Body.Contains("csrf=fixture-main"),"successful unpublished note removal submits note_ids and main account CSRF");
        await api.RemoveOtherFavoritesAsync(OtherFavoriteKind.PublishedNote,["23","24"]);Check(requests[^1].Path.Contains("/publish/del")&&requests[^1].Body.Contains("cvids=23%2C24"),"published note batch removal uses source cvids field");
        var article=await api.ArticleAsync("98");Check(article.Title=="title"&&article.CommentId==70&&article.Blocks.Count==2&&article.Blocks[0].Raw["text"]?["nodes"]?[0]?["word"]?["style"]?["bold"]?.GetValue<bool>()==true,"opus parser preserves paragraph tree and inline style metadata");
        Check(requests[^1].Path.Contains("timezone_offset=-480")&&requests[^1].Path.Contains("w_rid=")&&requests[^1].Cookie.Contains("DedeUserID=100"),"opus detail uses source WBI parameters and main account");
        var fallback=await api.ArticleAsync("99");Check(fallback is {Id:"123",Title:"legacy",CommentId:123,CommentType:12,Html:"<p>fixture</p>",IsLegacy:true}&&fallback.Stats["favorite"].Bool("status"),"opus fallback resolves native legacy article identity, status and content");
        var nested=await api.ArticleAsync("124",true);Check(nested.Blocks.Single().Raw.Long("para_type")==8&&nested.ShowHeader,"legacy native paragraphs use source opus.content.paragraphs nesting");
        var operations=await api.ArticleAsync("125",true);Check(operations.Blocks.Count==2&&!operations.ShowHeader&&operations.Html.Length==0&&operations.Blocks[1].Raw["link_card"]?["card"]?["common"].Str("jump_url")=="https://www.bilibili.com/video/BV1fixture","legacy operation cards preserve source video route and separate header behavior");
        var html=ArticleHtml.Parse("<p><b>before<img data-src='//fixture/image.jpg'>after</b><script>hidden fixture</script></p><ul><li><a href='https://www.bilibili.com/opus/12'>link</a></li></ul><pre>code &amp; words</pre>");
        Check(html.Select(x=>x.Raw.Long("para_type")).SequenceEqual(new long[]{1,2,1,1,7})&&html[2].Raw["text"]?["nodes"]?[0]?["word"]?["style"].Bool("bold")==true&&!string.Concat(html.Select(x=>x.Raw.ToJsonString())).Contains("hidden fixture"),"native HTML conversion preserves mixed inline image order/style and excludes script content");
        Check(html[1].Raw["pic"]?["pics"]?[0].Str("url")=="https://fixture/image.jpg"&&html[3].Raw["text"]?["nodes"]?[1]?["rich"].Str("jump_url")=="https://www.bilibili.com/opus/12"&&html[^1].Raw["code"].Str("content")=="code & words","native HTML conversion retains data-src images, list links and decoded code text");
        await api.ArticleFavoriteAsync("98",true);var payload=JsonNode.Parse(requests[^1].Body);Check(requests[^1].Media=="application/json"&&payload?["entity"]?["object_id_str"]?.ToString()=="98"&&payload?["action"]?.ToString()=="3"&&requests[^1].Path.Contains("csrf=fixture-main"),"opus favorite writes exact JSON entity/action with query CSRF");
        await api.TopicTopAsync("31");Check(requests[^1].Path.Contains("source=Web")&&requests[^1].Cookie.Contains("DedeUserID=300"),"topic header uses source recommendation account");
        var feed=await api.TopicFeedAsync("31","old",0);Check(feed.Entries.Count==2&&feed.Entries[0] is {Content:"body",Cover:"https://fixture/t.jpg"}&&feed.Entries[1].Fold=="展开"&&feed.Offset=="next"&&feed.Sort==2&&feed.Sorts.Single().Label=="最新","topic feed retains opus summary, folded item, source sort controls and offset");
        var details=await api.DetailsAsync(new("",0,"","","",0,"","",CourseId:41),default);Check(details.Parts.Single() is {Aid:1,Cid:2,EpisodeId:3}&&requests[^1].Cookie.Contains("DedeUserID=200"),"course resolver uses record account and source episode aid/cid/ep_id");
        var stream=await api.PlayAsync(details,2,80,default);Check(stream.Video=="https://fixture/stream"&&requests[^1].Path.Contains("/ogv/player/playview")&&requests[^1].Path.Contains("biz_type=pugv")&&requests[^1].Path.Contains("ep_id=3")&&requests[^1].Cookie.Contains("DedeUserID=400"),"course playback uses source OGV query, video_info wrapper and stream account");
        await api.CommentsAsync(1,1,default,33);Check(requests[^1].Path.Contains("type=33")&&requests[^1].Cookie.Contains("DedeUserID=200"),"course replies preserve source reply type 33 and record account");
        return failures;
    }
}
