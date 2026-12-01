using System.Text.Json.Nodes;
using Microsoft.UI.Xaml;
using PiliPiliNEXT.Core;

namespace PiliPiliNEXT;

public sealed partial class MainWindow
{
    private async Task VerifyDynamicDetailAsync(DynamicEntry dynamicItem,JsonObject results)
    {
        void Check(string name,bool pass)=>results[name]=pass;
        var previousSection=_section;var previousFeed=_activeDynamicFeed;
        await ShowDynamicDetailAsync(dynamicItem,true);await Task.Delay(100);
        Check("source-dynamic-detail-native-split",_section=="动态详情"&&PageContent.Content is Microsoft.UI.Xaml.Controls.Grid dynamicDetail&&FindChild<Controls.DynamicPanelView>(dynamicDetail) is not null);
        Check("source-dynamic-detail-author-title-and-ratio",PageTitle.Text==""&&HeaderTitle.Content is Controls.DynamicPanelView{HeaderOnly:true}&&HeaderActions.Children.OfType<Microsoft.UI.Xaml.Controls.Button>().Any(x=>Microsoft.UI.Xaml.Automation.AutomationProperties.GetName(x)=="页面比例调节"));
        if(PageContent.Content is Microsoft.UI.Xaml.Controls.Grid detailRoot)
        {
            var actionBar=detailRoot.Children.OfType<Microsoft.UI.Xaml.Controls.Grid>().FirstOrDefault(x=>Microsoft.UI.Xaml.Controls.Grid.GetRow(x)==1);
            Check("source-dynamic-detail-four-source-actions",actionBar?.Children.OfType<Microsoft.UI.Xaml.Controls.Button>().Select(Microsoft.UI.Xaml.Automation.AutomationProperties.GetName).SequenceEqual(new[]{"转发","分享","评论","点赞"})==true);
        }
        var detailState=_activeDynamicDetail;var switchDetail=_switchDynamicDetailTab;
        if(detailState is not null&&switchDetail is not null)
        {
            await switchDetail(2);await switchDetail(0);var nextLikePage=detailState.Pages[2];await switchDetail(2);
            Check("source-dynamic-detail-reaction-tabs-and-cache",detailState.Ready[0]&&detailState.Ready[2]&&detailState.Pages[2]==nextLikePage&&detailState.Counts[0]>=0&&detailState.Counts[2]>=0);
            await switchDetail(1);var desktopSize=AppWindow.Size;var scale=Root.XamlRoot.RasterizationScale;
            try
            {
                AppWindow.Resize(new((int)(500*scale),(int)(760*scale)));await Task.Delay(180);
                var replyList=PageContent.Content is DependencyObject detailPage?FindChild<Microsoft.UI.Xaml.Controls.ListView>(detailPage):null;
                Check("source-dynamic-detail-portrait-card-header",replyList?.Header is Microsoft.UI.Xaml.Controls.StackPanel header&&header.Children.OfType<Controls.DynamicPanelView>().Any());
                if(replyList is not null&&FindScroll(replyList) is {} replyScroll&&PageContent.Content is DependencyObject portraitPage&&FindChild<Controls.DynamicPanelView>(portraitPage) is {} portraitCard)
                {
                    replyScroll.ChangeView(null,portraitCard.ActualHeight+3,null,true);await Task.Delay(100);
                    Check("source-dynamic-detail-portrait-sticky-tabs",replyList.Header is Microsoft.UI.Xaml.Controls.StackPanel pinnedHeader&&!pinnedHeader.Children.OfType<Microsoft.UI.Xaml.Controls.StackPanel>().Any()&&pinnedHeader.Children.OfType<Microsoft.UI.Xaml.Controls.Border>().Any());
                    Check("source-dynamic-detail-scroll-reveals-author-title",HeaderTitle.Visibility==Visibility.Visible);
                    replyScroll.ChangeView(null,0,null,true);await Task.Delay(100);
                    Check("source-dynamic-detail-tabs-unpin",replyList.Header is Microsoft.UI.Xaml.Controls.StackPanel restoredHeader&&restoredHeader.Children.OfType<Microsoft.UI.Xaml.Controls.StackPanel>().Any()&&HeaderTitle.Visibility==Visibility.Collapsed);
                }
            }
            finally{AppWindow.Resize(desktopSize);await Task.Delay(100);}
        }
        await ReturnToSourceRouteAsync();Check("source-dynamic-detail-return",_section==previousSection&&ReferenceEquals(previousFeed,_activeDynamicFeed));

    }
    private async Task RunDynamicDetailDiagnosticsAsync()
    {
        var results=new JsonObject();var unhandled=App.UiUnhandledCount;
        try
        {
            var page=await _api.DynamicFeedAsync("all","",ct:_pageLoad.Token);
            var item=page.Items.First(x=>x.CommentId>0&&x.Modules?["module_stat"]?["like"].Long("count")>0&&x.Modules?["module_stat"]?["like"].Bool("forbidden")!=true);
            await VerifyDynamicDetailAsync(item,results);results["no-unhandled-xaml-errors"]=App.UiUnhandledCount==unhandled;
        }
        catch(Exception ex){results["errorType"]=ex.GetType().Name;}
        finally
        {
            var args=Environment.GetCommandLineArgs();var index=Array.IndexOf(args,"--verify-detail-ui");var path=Path.GetFullPath(args[index+1]);Directory.CreateDirectory(Path.GetDirectoryName(path)!);File.WriteAllText(path,results.ToJsonString(BackupDocument.JsonOptions));if(args.Contains("--verify-exit"))await RequestShutdownAsync();
        }
    }
}
