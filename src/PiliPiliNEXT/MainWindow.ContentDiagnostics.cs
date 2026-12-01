using System.Text.Json.Nodes;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using PiliPiliNEXT.Controls;
using PiliPiliNEXT.Core;

namespace PiliPiliNEXT;

public sealed partial class MainWindow
{
    private sealed class ContentFixtureHandler:HttpMessageHandler
    {protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken ct)=>Task.FromException<HttpResponseMessage>(new InvalidOperationException("测试页面不会访问账号或提交操作。"));}
    private BiliClient? _contentFixtureApi;
    private BiliClient ContentFixtureApi=>_contentFixtureApi??=new(new BackupDocument(),new ContentFixtureHandler());
    private static IEnumerable<T> ContentDescendants<T>(DependencyObject root) where T:DependencyObject
    {
        for(var i=0;i<VisualTreeHelper.GetChildrenCount(root);i++){var child=VisualTreeHelper.GetChild(root,i);if(child is T match)yield return match;foreach(var descendant in ContentDescendants<T>(child))yield return descendant;}
    }
    // Explicit developer-only fixture route. No production account writes are invoked.
    private (ScrollViewer Page,VotePanelView Vote,List<DynamicPanelView> Cards) BuildContentFixture()
    {
        var body=new StackPanel{Spacing=16,Padding=new(24),MaxWidth=625,HorizontalAlignment=HorizontalAlignment.Center};
        var choices=Enumerable.Range(1,5).Select(i=>new VoteChoice(i,"测试选项 "+i,"",i*3)).ToList();var model=new DynamicVote(99,"投票交互测试","满额再选择时替换最早选中的项；此页面不会提交账号操作。","","",0,DateTimeOffset.UtcNow.AddDays(1).ToUnixTimeSeconds(),2,0,45,choices,[]);
        var vote=new VotePanelView(new(ContentFixtureApi,model),_pageLoad.Token);vote.Failed+=(_,_)=>Tip("本地交互测试不会提交账号操作");body.Children.Add(vote);
        var forms=new[]{
            """{"type":"ADDITIONAL_TYPE_UGC","ugc":{"title":"转发的投稿标题","desc_second":"原版附加投稿说明"}}""",
            """{"type":"ADDITIONAL_TYPE_RESERVE","reserve":{"rid":7,"state":0,"title":"直播预约标题","desc1":{"text":"明天 20:00"},"desc2":{"text":"6人预约"},"button":{"status":0,"type":1,"uncheck_text":"预约","check_text":"已预约"}}}""",
            """{"type":"ADDITIONAL_TYPE_UPOWER_LOTTERY","upower_lottery":{"title":"充电抽奖标题","hint":{"text":"活动提示"},"desc":{"text":"抽奖说明"},"button":{"jump_style":{"text":"参与"}}}}""",
            """{"type":"ADDITIONAL_TYPE_GOODS","goods":{"items":[{"name":"商品标题","price":"12.00","jump_desc":"去看看"}]}}""",
            """{"type":"ADDITIONAL_TYPE_VOTE","vote":{"vote_id":99,"title":"投票标题","join_num":123,"type":0}}""",
            """{"type":"ADDITIONAL_TYPE_COMMON","common":{"title":"通用卡片标题","desc1":"第一行说明","desc2":"第二行说明"}}""",
            """{"type":"ADDITIONAL_TYPE_MATCH","match":{"match_info":{"title":"赛事标题","sub_title":"今日比赛","left_team":{"name":"队伍 A"},"right_team":{"name":"队伍 B"},"center_top":["1",":","0"],"center_bottom":"进行中"}}}"""
        };
        var cards=new List<DynamicPanelView>();foreach(var form in forms){var raw=new JsonObject{["id_str"]="fixture",["modules"]=new JsonObject{["module_author"]=new JsonObject{["name"]="附加卡片测试",["pub_ts"]=DateTimeOffset.UtcNow.AddMinutes(-8).ToUnixTimeSeconds()},["module_dynamic"]=new JsonObject{["additional"]=JsonNode.Parse(form)}}};if(cards.Count==0&&raw["modules"]?["module_dynamic"] is JsonObject dynamic){dynamic["desc"]=new JsonObject{["text"]="链接测试",["rich_text_nodes"]=new JsonArray(new JsonObject{["type"]="RICH_TEXT_NODE_TYPE_WEB",["text"]="链接测试",["jump_url"]="https://example.com/"})};}var card=new DynamicPanelView{IsDetail=true,Item=DynamicEntry.From(raw)};var events=new List<string>();card.Requested+=(_,args)=>{events.Add(args.Action);Tip("测试事件："+string.Join(" / ",events));};cards.Add(card);body.Children.Add(card);}
        return(new ScrollViewer{Content=body,HorizontalScrollMode=ScrollMode.Disabled},vote,cards);
    }
    private async Task RunContentDiagnosticsAsync()
    {
        var results=new JsonObject();var original=Root.RequestedTheme;var unhandled=App.UiUnhandledCount;
        void Check(string name,bool value)=>results[name]=value;
        try
        {
            BeginSourceRoute("动态控件验证");var fixture=BuildContentFixture();ShowPage(fixture.Page);await Task.Delay(150);
            Check("source-additional-all-seven-native-branches",fixture.Cards.Count==7&&fixture.Cards.All(x=>x.ActualHeight>50));
            fixture.Vote.SelectChoice(1);fixture.Vote.SelectChoice(2);fixture.Vote.SelectChoice(3);Check("native-vote-source-max-choice-replacement",fixture.Vote.Controller.Selected.SequenceEqual(new[]{2,3}));
            Check("native-vote-original-check-and-submit-labels",ContentDescendants<CheckBox>(fixture.Vote).Select(x=>x.Content?.ToString()).SequenceEqual(new[]{"显示比例","匿名"})&&ContentDescendants<Button>(fixture.Vote).Any(x=>x.Content?.ToString()=="投票"));
            foreach(var theme in new[]{ElementTheme.Light,ElementTheme.Dark})
            {
                Root.RequestedTheme=theme;await Task.Delay(70);var muted=ContentDescendants<TextBlock>(fixture.Cards[0]).FirstOrDefault(x=>x.Text=="原版附加投稿说明");var heading=ContentDescendants<TextBlock>(fixture.Cards[0]).FirstOrDefault(x=>x.Text=="转发的投稿标题");Check("native-additional-muted-"+theme,muted?.Foreground is SolidColorBrush b&&heading?.Foreground is SolidColorBrush f&&b.Color!=f.Color);
            }
            var choices=Enumerable.Range(1,7).Select(i=>new VoteChoice(i,"图片选项 "+i,"",i)).ToList();var model=new DynamicVote(100,"图片投票测试","","","",0,DateTimeOffset.UtcNow.AddHours(1).ToUnixTimeSeconds(),1,1,28,choices,[]);var pictureVote=new VotePanelView(new(ContentFixtureApi,model),_pageLoad.Token){Width=300};ShowPage(new ScrollViewer{Content=pictureVote});await Task.Delay(100);pictureVote.SelectChoice(2);await Task.Delay(100);results["pictureVoteWidth"]=pictureVote.ActualWidth;results["pictureVoteImages"]=ContentDescendants<ViewportImage>(pictureVote).Count();Check("native-picture-vote-narrow-layout",pictureVote.ActualWidth==300&&pictureVote.Controller.Selected.SequenceEqual(new[]{2})&&ContentDescendants<ViewportImage>(pictureVote).Count()==7);
            var cardForms=new[]{
                """{"type":"LINK_CARD_TYPE_UGC","ugc":{"title":"投稿标题","desc_second":"投稿说明"}}""",
                """{"type":"LINK_CARD_TYPE_COMMON","common":{"title":"通用标题","desc1":"首行说明","desc2":"次行说明"}}""",
                """{"type":"LINK_CARD_TYPE_LIVE","live":{"title":"直播标题","desc_first":"直播首行","desc_second":"直播次行"}}""",
                """{"type":"LINK_CARD_TYPE_OPUS","opus":{"title":"专栏标题","author":{"name":"专栏作者"},"stat":{"view":23}}}""",
                """{"type":"LINK_CARD_TYPE_MUSIC","music":{"title":"音乐标题","label":"音乐说明"}}""",
                """{"type":"LINK_CARD_TYPE_EVA3_VIDEO","eva3_video":{"info":{"title":"新版视频标题","video_ts":{"duration_text":"1:23"},"stat_infos":[{"text":"视频统计"}]}}}""",
                """{"type":"LINK_CARD_TYPE_EVA3_OPUS","eva3_opus":{"info":{"title":"新版专栏标题","author_name":"新版专栏作者","badge":"专栏","view":"3阅读","reply":"2评论","pics":[{"src":""}]}}}""",
                """{"type":"LINK_CARD_TYPE_ITEM_NULL","oid":"123","item_null":{"text":"失效卡片"}}""",
                """{"type":"LINK_CARD_TYPE_VOTE","oid":"99","vote":{"desc":"专栏投票标题","join_num":4}}""",
                """{"type":"LINK_CARD_TYPE_GOODS","goods":{"items":[{"name":"专栏商品标题","brief":"商品说明","price":"12.00"}]}}"""
            };
            var articles=new StackPanel{Width=400,Spacing=8};foreach(var form in cardForms)articles.Children.Add(new ArticleBlockView{Source=new JsonObject{["para_type"]=6,["link_card"]=new JsonObject{["card"]=JsonNode.Parse(form)}}});ShowPage(new ScrollViewer{Content=articles});await Task.Delay(120);
            var labels=ContentDescendants<TextBlock>(articles).Select(x=>x.Text).ToList();Check("native-article-all-ten-link-card-branches",articles.Children.Count==10&&articles.Children.OfType<FrameworkElement>().All(x=>x.ActualHeight>20)&&new[]{"投稿说明","直播次行","专栏作者 · 23阅读","音乐说明","视频统计","1:23","专栏投票标题","商品说明","12.00起"}.All(labels.Contains));
            Check("native-article-source-horizontal-cover-size",ContentDescendants<ViewportImage>(articles).All(x=>x.ActualWidth==104&&x.ActualHeight==65));
            await VerifyUserListInteractionAsync(results);
            await VerifyLiveInteractionAsync(results);
            Check("native-content-no-unhandled",App.UiUnhandledCount==unhandled);
        }
        catch(Exception ex){results["errorType"]=ex.GetType().Name;}
        finally
        {
            Root.RequestedTheme=original;var args=Environment.GetCommandLineArgs();var index=Array.IndexOf(args,"--verify-content-ui");var path=index>=0&&index+1<args.Length?Path.GetFullPath(args[index+1]):Path.Combine(Services.AppStore.Root,"content-check.json");Directory.CreateDirectory(Path.GetDirectoryName(path)!);File.WriteAllText(path,results.ToJsonString(BackupDocument.JsonOptions));if(args.Contains("--verify-exit"))await RequestShutdownAsync();else{var fixture=BuildContentFixture();ShowPage(fixture.Page);}
        }
    }
}
