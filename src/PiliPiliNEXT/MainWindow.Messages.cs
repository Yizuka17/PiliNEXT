using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media.Imaging;
using System.Text.Json.Nodes;
using PiliPiliNEXT.Core;
namespace PiliPiliNEXT;
public sealed partial class MainWindow
{
    private async Task RefreshMessageBadgeAsync(CancellationToken ct)
    {
        try
        {
            if(_store.Backup.Mid()=="0"||_store.Bool("incognito")){RailUnread.Visibility=PortraitUnread.Visibility=Visibility.Collapsed;return;}
            var mid=_store.Backup.Mid();long count;
            try{count=await _api.TotalMessageUnreadAsync(ct);}catch(OperationCanceledException){throw;}catch(Exception){var data=await _api.MessageUnreadAsync(ct);count=data.Long("reply")+data.Long("at")+data.Long("like")+data.Long("sys_msg");}
            ct.ThrowIfCancellationRequested();if(_closed||mid!=_store.Backup.Mid())return;RailUnread.Text=PortraitUnread.Text=count>99?"99+":count.ToString();RailUnread.Visibility=PortraitUnread.Visibility=count>0?Visibility.Visible:Visibility.Collapsed;
        }
        catch(OperationCanceledException){}catch(Exception){}
    }
    private async Task ShowNativeMessagesAsync(bool remember=true)
    {
        BeginSourceRoute("消息",remember);_restoreSourcePage=()=>ShowNativeMessagesAsync(false);var ct=_pageLoad.Token;
        var page=new Grid();page.RowDefinitions.Add(new(){Height=GridLength.Auto});page.RowDefinitions.Add(new(){Height=new(1,GridUnitType.Star)});
        var tabs=new StackPanel{Orientation=Orientation.Horizontal,Spacing=4};page.Children.Add(new ScrollViewer{Content=tabs,HorizontalScrollMode=ScrollMode.Enabled,HorizontalScrollBarVisibility=ScrollBarVisibility.Hidden,VerticalScrollMode=ScrollMode.Disabled});
        var content=new StackPanel{Spacing=6,Padding=new(8,12,8,12)};var scroll=Scroller(content);Grid.SetRow(scroll,1);page.Children.Add(scroll);ShowPage(page);
        var names=new[]{"回复我的","@ 我的","收到的赞","系统通知","私信"};var kinds=new[]{"reply","at","like","system","dm"};var buttons=new List<Microsoft.UI.Xaml.Controls.Primitives.ToggleButton>();var selected=0;var generation=0;
        async Task Select(int index)
        {
            selected=index;var version=++generation;foreach(var button in buttons)button.IsChecked=Equals(button.Tag,index);content.Children.Clear();scroll.ChangeView(null,0,null,true);
            var kind=kinds[index];var status=Text("正在加载…",13);content.Children.Add(status);
            if(_store.Backup.Mid()=="0"){status.Text="请先登录";return;}
            long cursor=0,time=0;var loading=false;var seen=new HashSet<long>();
            async Task Load()
            {
                if(loading||ct.IsCancellationRequested||version!=generation)return;loading=true;status.Text="正在加载…";
                try
                {
                    if(kind=="dm"){await FillSessionsAsync(content,ct,()=>version==generation);if(!ct.IsCancellationRequested&&version==generation)status.Text="";return;}
                    var data=await _api.InboxAsync(kind,cursor,time,ct);ct.ThrowIfCancellationRequested();if(version!=generation)return;
                    if(content.Children.LastOrDefault() is Button old&&Equals(old.Tag,"more"))content.Children.Remove(old);
                    foreach(var item in data.Items)
                    {
                        if(item.Id>0&&!seen.Add(item.Id))continue;
                        var row=new Grid{ColumnSpacing=10,Padding=new(4,10,4,10)};row.ColumnDefinitions.Add(new(){Width=GridLength.Auto});row.ColumnDefinitions.Add(new(){Width=new(1,GridUnitType.Star)});
                        var avatar=new PersonPicture{Width=40,Height=40,VerticalAlignment=VerticalAlignment.Top};if(Uri.TryCreate(item.Avatar,UriKind.Absolute,out var face))avatar.ProfilePicture=new BitmapImage(face){DecodePixelWidth=80};
                        var identity=AsyncButton("",()=>item.Mid>0?ShowUserAsync(item.Mid):Task.CompletedTask);identity.Content=avatar;identity.Style=(Style)Application.Current.Resources["PiliIconButton"];identity.Padding=new(0);row.Children.Add(identity);
                        var body=new StackPanel{Spacing=4};body.Children.Add(Text(item.Name,14));body.Children.Add(new TextBlock{Text=item.Content,TextWrapping=TextWrapping.Wrap});if(item.Secondary.Length>0&&item.Secondary!=item.Content)body.Children.Add(new TextBlock{Text=item.Secondary,TextWrapping=TextWrapping.Wrap,Opacity=.7,FontSize=12});body.Children.Add(Text(item.Time,11));
                        if(kind=="like"&&item.Id>0)body.Children.Add(AsyncButton("点赞详情",()=>ShowLikeDetailAsync(item.Id,item.Link,item.Counts)));if(item.Link.Length>0)body.Children.Add(AsyncButton("查看原内容",()=>OpenContentLinkAsync(item.Link)));
                        var bv=System.Text.RegularExpressions.Regex.Match(item.Link,"BV[0-9A-Za-z]{10}");if(bv.Success)body.Children.Add(AsyncButton("打开视频",()=>OpenVideoAsync(new(bv.Value,0,"","","",0,"",""))));
                        Grid.SetColumn(body,1);row.Children.Add(body);content.Children.Add(Card(row));
                    }
                    status.Text=seen.Count==0&&data.Items.Length==0?"暂无消息":"";
                    if(data.HasMore&&data.Cursor!=cursor){cursor=data.Cursor;time=data.Time;var more=AsyncButton("加载更多",Load);more.Tag="more";more.HorizontalAlignment=HorizontalAlignment.Stretch;content.Children.Add(more);}
                }
                catch(OperationCanceledException){}catch(Exception ex){if(!ct.IsCancellationRequested&&version==generation){status.Text=Friendly(ex);var retry=AsyncButton("重试",Load);retry.Tag="more";content.Children.Add(retry);}}
                finally{loading=false;}
            }
            await Load();
        }
        for(var i=0;i<names.Length;i++){var n=i;var button=new Microsoft.UI.Xaml.Controls.Primitives.ToggleButton{Content=names[i],Tag=i,Style=(Style)Application.Current.Resources["PiliTab"]};button.Click+=async(_,_)=>await Select(n);buttons.Add(button);tabs.Children.Add(button);}
        await Select(0);if(!ct.IsCancellationRequested)_=RefreshMessageBadgeAsync(ct);
    }
    private async Task FillSessionsAsync(StackPanel content,CancellationToken ct,Func<bool> active)
    {
        var data=await _api.GetAsync("https://api.vc.bilibili.com/session_svr/v1/session_svr/get_sessions",new(){["session_type"]="1",["group_fold"]="1",["unfollow_fold"]="0",["sort_rule"]="2",["build"]="0",["mobi_app"]="web"},ct:ct);ct.ThrowIfCancellationRequested();if(!active())return;
        var rows=data["session_list"].Items().OfType<JsonObject>().ToArray();if(rows.Length==0){content.Children.Add(Text("暂无私信"));return;}
        JsonNode? users=null;try{var ids=string.Join(",",rows.Select(x=>x.Long("talker_id")).Where(x=>x>0));if(ids.Length>0)users=await _api.GetAsync("/x/polymer/pc-electron/v1/user/cards",new(){["uids"]=ids},ct:ct);}catch(OperationCanceledException){return;}catch(Exception){}
        ct.ThrowIfCancellationRequested();if(!active())return;
        foreach(var row in rows)
        {
            var mid=row.Long("talker_id");var user=(users as JsonObject)?[mid.ToString()];var name=user.Str("name",user.Str("uname","用户 "+mid));var type=(int)row.Long("session_type",1);
            var block=new StackPanel{Spacing=4};block.Children.Add(Text(name+(row.Long("unread_count")>0?" · "+row.Long("unread_count")+" 条未读":""),15));block.Children.Add(new TextBlock{Text=MessageText(row["last_msg"]),TextTrimming=TextTrimming.CharacterEllipsis,MaxLines=1,Opacity=.7});
            var open=AsyncButton("",()=>ShowConversationAsync(mid,type,name));open.Content=block;open.HorizontalAlignment=HorizontalAlignment.Stretch;open.HorizontalContentAlignment=HorizontalAlignment.Stretch;content.Children.Add(open);
        }
    }
    private static string MessageText(JsonNode? message)
    {
        var content=message.Str("content");try{return JsonNode.Parse(content).Str("content","[非文本消息]");}catch(System.Text.Json.JsonException){return content.Length>0?content:"[消息]";}
    }
    private async Task ShowConversationAsync(long mid,int type,string name)
    {
        BeginSourceRoute(name);_restoreSourcePage=()=>ShowConversationAsync(mid,type,name);var ct=_pageLoad.Token;
        var root=new Grid{RowSpacing=6,Padding=new(8)};
        root.RowDefinitions.Add(new(){Height=GridLength.Auto});root.RowDefinitions.Add(new(){Height=new(1,GridUnitType.Star)});root.RowDefinitions.Add(new(){Height=GridLength.Auto});
        var top=new StackPanel{Orientation=Orientation.Horizontal,Spacing=6};top.Children.Add(AsyncButton("查看用户主页",()=>ShowUserAsync(mid)));root.Children.Add(top);
        var list=new StackPanel{Spacing=8};var scroll=Scroller(list);Grid.SetRow(scroll,1);root.Children.Add(scroll);
        var composer=new Grid{ColumnSpacing=8};composer.ColumnDefinitions.Add(new(){Width=new(1,GridUnitType.Star)});composer.ColumnDefinitions.Add(new(){Width=GridLength.Auto});
        var input=new TextBox{PlaceholderText="输入消息",AcceptsReturn=true,TextWrapping=TextWrapping.Wrap,MaxHeight=130};composer.Children.Add(input);
        var send=new Button{Content="发送",VerticalAlignment=VerticalAlignment.Bottom};Grid.SetColumn(send,1);composer.Children.Add(send);Grid.SetRow(composer,2);root.Children.Add(composer);ShowPage(root);
        var messages=new List<PrivateMessage>();long before=0;var hasMore=true;var loading=false;var sending=false;var status=Text("",12);
        var account=_store.Backup.Mid();var enabled=type==1&&!_store.Bool("incognito")&&account!="0";input.IsEnabled=send.IsEnabled=enabled;
        Button more=null!;more=AsyncButton("加载更多",()=>Load(false));top.Children.Add(more);top.Children.Add(AsyncButton("刷新",()=>Load(true)));
        void Render()
        {
            list.Children.Clear();list.Children.Add(status);
            foreach(var message in messages)
            {
                var own=message.Sender.ToString()==account;
                var bubble=new TextBlock{Text=message.DisplayText,TextWrapping=TextWrapping.Wrap,MaxWidth=Math.Max(140,Math.Min(600,root.ActualWidth*.72))};
                var card=Card(bubble);card.HorizontalAlignment=own?HorizontalAlignment.Right:HorizontalAlignment.Left;
                if(own&&message.Key>0&&message.Status==0&&message.Type!=5&&enabled)
                {
                    var menu=new MenuFlyout();var recall=new MenuFlyoutItem{Text="撤回"};menu.Items.Add(recall);card.ContextFlyout=menu;
                    recall.Click+=async(_,_)=>{if(sending||ct.IsCancellationRequested||account!=_store.Backup.Mid()||!await ConfirmLibraryAsync("撤回消息","确认撤回该条私信？"))return;try{sending=true;await _api.RecallPrivateMessageAsync(mid,message,ct);ct.ThrowIfCancellationRequested();var index=messages.IndexOf(message);if(index>=0)messages[index]=message with{Status=1};Render();}catch(OperationCanceledException){}catch(Exception ex){if(!ct.IsCancellationRequested)Report(ex);}finally{sending=false;}};
                }
                list.Children.Add(card);
            }
            more.IsEnabled=hasMore&&!loading;
        }
        async Task Load(bool reset)
        {
            if(loading||ct.IsCancellationRequested||!reset&&!hasMore)return;loading=true;more.IsEnabled=false;status.Text="正在加载…";
            try
            {
                var page=await _api.PrivateMessagesAsync(mid,type,reset?0:before,ct);ct.ThrowIfCancellationRequested();
                if(reset){messages.Clear();before=0;}
                var seen=messages.Where(x=>x.Sequence>0).Select(x=>x.Sequence).ToHashSet();
                messages.InsertRange(0,page.Messages.Where(x=>x.Sequence<=0||seen.Add(x.Sequence)));
                messages.Sort((a,b)=>a.Sequence.CompareTo(b.Sequence));
                var cursor=page.MinSequence>0?page.MinSequence:page.Messages.FirstOrDefault()?.Sequence??0;
                hasMore=page.HasMore&&cursor>0&&cursor!=before;before=cursor;
                status.Text=messages.Count==0?"暂无消息":"";
                Render();if(reset){scroll.UpdateLayout();scroll.ChangeView(null,scroll.ScrollableHeight,null,true);}
            }
            catch(OperationCanceledException){}catch(Exception ex){if(!ct.IsCancellationRequested){status.Text=Friendly(ex);Render();}}
            finally{loading=false;if(!ct.IsCancellationRequested)more.IsEnabled=hasMore;}
        }
        send.Click+=async(_,_)=>{if(sending||ct.IsCancellationRequested||string.IsNullOrWhiteSpace(input.Text)||account!=_store.Backup.Mid())return;var draft=input.Text;sending=true;send.IsEnabled=false;
            try{var message=await _api.SendPrivateMessageAsync(mid,draft,ct);ct.ThrowIfCancellationRequested();if(input.Text==draft)input.Text="";messages.Add(message);Render();scroll.UpdateLayout();scroll.ChangeView(null,scroll.ScrollableHeight,null,true);Tip("发送成功");await Load(true);}
            catch(OperationCanceledException){}catch(Exception ex){if(!ct.IsCancellationRequested)Report(ex);}finally{sending=false;if(!ct.IsCancellationRequested)send.IsEnabled=enabled;}};
        Render();await Load(true);
    }
}
