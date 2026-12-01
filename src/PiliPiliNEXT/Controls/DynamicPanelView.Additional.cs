using System.Text.Json.Nodes;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using PiliPiliNEXT.Core;
using PiliPiliNEXT.Services;

namespace PiliPiliNEXT.Controls;

public sealed partial class DynamicPanelView
{
    // dynamics/widgets/additional_panel.dart::addWidget. Each source branch keeps its
    // own cover size, text rows, trailing action and destination.
    private FrameworkElement? Additional(JsonNode source)
    {
        var type=source.Str("type");FrameworkElement? content=null;
        TextBlock Label(string value,int size=13,bool muted=false)
        {var label=Text(value,size);label.MaxLines=1;label.TextTrimming=TextTrimming.CharacterEllipsis;if(muted)ThemeBinding.Foreground(label,"PiliMutedBrush");return label;}
        Button Trailing(string title,Action action,bool enabled=true)
        {var button=new Button{Content=title,MinHeight=36,Padding=new(10,4,10,4),CornerRadius=new(6),IsEnabled=enabled,VerticalAlignment=VerticalAlignment.Center};ThemeBinding.Background(button,"PiliSelectedBrush");button.Click+=(_,_)=>action();return button;}
        FrameworkElement Cover(string url,double width,double height)
        {return new Border{Width=width,Height=height,CornerRadius=new(6),Child=new ViewportImage{Url=Json.ImageUrl(url),DecodeWidth=(int)(width*2)}};}
        Grid Row(StackPanel labels,FrameworkElement? leading=null,FrameworkElement? trailing=null,double vertical=8,Action? tap=null)
        {
            var row=new Grid{Padding=new(12,vertical,12,vertical),ColumnSpacing=10};row.ColumnDefinitions.Add(new(){Width=GridLength.Auto});row.ColumnDefinitions.Add(new(){Width=new(1,GridUnitType.Star)});row.ColumnDefinitions.Add(new(){Width=GridLength.Auto});
            labels.VerticalAlignment=VerticalAlignment.Center;Grid.SetColumn(labels,1);row.Children.Add(labels);if(leading is not null)row.Children.Add(leading);if(trailing is not null){Grid.SetColumn(trailing,2);row.Children.Add(trailing);}
            row.Tapped+=(_,args)=>{var origin=args.OriginalSource as DependencyObject;while(origin is not null&&origin!=row){if(origin is ButtonBase){args.Handled=true;return;}origin=VisualTreeHelper.GetParent(origin);}tap?.Invoke();args.Handled=true;};
            return row;
        }
        Action Link(string url)=>()=>Request("link",url);
        StackPanel Labels()=>new(){Spacing=2};
        switch(type)
        {
            case "ADDITIONAL_TYPE_UGC" when source["ugc"] is {} ugc:
            {
                var labels=Labels();var title=Label(ugc.Str("title"),14);title.MaxLines=2;labels.Children.Add(title);labels.Children.Add(Label(ugc.Str("desc_second"),13,true));content=Row(labels,Cover(ugc.Str("cover"),120,75),tap:Link(ugc.Str("jump_url")));break;
            }
            case "ADDITIONAL_TYPE_RESERVE" when source["reserve"] is {} reserve&&reserve.Long("state")!=-1&&reserve["title"] is not null:
            {
                var labels=Labels();labels.Children.Add(Label(reserve.Str("title"),14));labels.Children.Add(Label(reserve["desc1"].Str("text")+(reserve["desc2"].Str("text") is {Length:>0} desc?"    "+desc:""),13,true));
                if(reserve["desc3"].Str("text") is {Length:>0} gift){var link=new HyperlinkButton{Content="🎁 "+gift,Padding=new(0),FontSize=13};link.Click+=(_,_)=>Request("link",reserve["desc3"].Str("jump_url"));labels.Children.Add(link);}
                Button? action=null;if(reserve["button"] is {} button){var jump=button.Str("jump_url");var reserved=button.Long("status")==button.Long("type");action=Trailing(button.Str("jump_text",button.Str(reserved?"check_text":"uncheck_text")),()=>{if(jump.Length>0)Request("link",jump);else Request("reserve",reserve);},jump.Length>0||button.Long("disable")!=1);if(reserved&&jump.Length==0)ThemeBinding.Foreground(action,"PiliMutedBrush");}
                content=Row(labels,trailing:action,vertical:10);break;
            }
            case "ADDITIONAL_TYPE_UPOWER_LOTTERY" when source["upower_lottery"] is {} lottery:
            {
                var labels=Labels();if(lottery.Str("title") is {Length:>0} title)labels.Children.Add(Label(title,14));if(lottery["hint"].Str("text") is {Length:>0} hint)labels.Children.Add(Label(hint,13,true));if(lottery["desc"].Str("text") is {Length:>0} gift){var link=new HyperlinkButton{Content="🎁 "+gift,Padding=new(0),FontSize=13};link.Click+=(_,_)=>Request("link",lottery["desc"].Str("jump_url"));labels.Children.Add(link);}var button=lottery["button"];content=Row(labels,trailing:button is null?null:Trailing(button["jump_style"].Str("text",button["check"].Str("text")),Link(button.Str("jump_url")),button.Str("jump_url").Length>0),tap:Link(lottery.Str("jump_url")));break;
            }
            case "ADDITIONAL_TYPE_GOODS" when source["goods"] is {} goods:
            {
                var rows=new StackPanel();foreach(var good in goods["items"].Items()){var labels=Labels();labels.Children.Add(Label(good.Str("name"),14));if(good.Str("price") is {Length:>0} price){var cost=Label(price+" 起");ThemeBinding.Foreground(cost,"AccentTextFillColorPrimaryBrush");labels.Children.Add(cost);}var url=good.Str("jump_url");rows.Children.Add(Row(labels,good.Str("cover").Length>0?Cover(good.Str("cover"),45,45):null,good.Str("jump_desc") is {Length:>0} jump?Trailing(jump,Link(url)):null,tap:Link(url)));}if(rows.Children.Count>0)content=rows;break;
            }
            case "ADDITIONAL_TYPE_VOTE" when source["vote"] is {} vote:
            {
                var labels=Labels();if(vote.Str("title") is {Length:>0} title)labels.Children.Add(Label(title,14));labels.Children.Add(Label(Json.Count(vote.Long("join_num"))+"人参与",13,true));var icon=new Border{Width=70,Height=50,CornerRadius=new(8),Child=Icon("\uE26B",24)};ThemeBinding.Background(icon,"PiliSelectedBrush");Action open=()=>Request("vote",vote.Long("vote_id"));content=Row(labels,icon,Trailing("参与",open),tap:open);break;
            }
            case "ADDITIONAL_TYPE_COMMON" when source["common"] is {} common:
            {
                var labels=Labels();if(common.Str("title") is {Length:>0} title)labels.Children.Add(Label(title,14));foreach(var key in new[]{"desc1","desc2"})if(common.Str(key) is {Length:>0} desc)labels.Children.Add(Label(desc,13,true));var button=common["button"];content=Row(labels,common.Str("cover").Length>0?Cover(common.Str("cover"),45,45):null,button.Str("jump_url").Length>0?Trailing(button?["jump_style"].Str("text")??"",Link(button.Str("jump_url"))):null,tap:Link(common.Str("jump_url")));break;
            }
            case "ADDITIONAL_TYPE_MATCH" when source["match"] is {} match:
            {
                var info=match["match_info"];var row=new Grid{Padding=new(12,8,12,8),ColumnSpacing=12};foreach(var width in new[]{GridLength.Auto,new(1,GridUnitType.Star),GridLength.Auto,new(1,GridUnitType.Star),GridLength.Auto})row.ColumnDefinitions.Add(new(){Width=width});
                var title=Labels();if(info.Str("title").Length>0)title.Children.Add(Label(info.Str("title")));if(info.Str("sub_title").Length>0)title.Children.Add(Label(info.Str("sub_title"),13,true));row.Children.Add(title);
                foreach(var (key,index) in new[]{("left_team",1),("right_team",3)})if(info?[key] is {} team){var part=Labels();part.HorizontalAlignment=index==1?HorizontalAlignment.Right:HorizontalAlignment.Left;part.Children.Add(Cover(team.Str("pic"),30,30));part.Children.Add(Label(team.Str("name")));Grid.SetColumn(part,index);row.Children.Add(part);}
                var center=Labels();center.HorizontalAlignment=HorizontalAlignment.Center;if(info?["center_top"] is JsonArray values){var score=Label(string.Join(' ',values.Items().Select(x=>x.ToString())),16);score.FontWeight=Microsoft.UI.Text.FontWeights.Bold;center.Children.Add(score);}if(info.Str("center_bottom").Length>0)center.Children.Add(Label(info.Str("center_bottom"),13,true));Grid.SetColumn(center,2);row.Children.Add(center);
                if(match["button"] is {} button){var action=Trailing(button["jump_style"].Str("text"),Link(button.Str("jump_url")));Grid.SetColumn(action,4);row.Children.Add(action);}row.Tapped+=(_,args)=>{var origin=args.OriginalSource as DependencyObject;while(origin is not null&&origin!=row){if(origin is ButtonBase){args.Handled=true;return;}origin=VisualTreeHelper.GetParent(origin);}Request("link",match.Str("jump_url"));args.Handled=true;};content=row;break;
            }
        }
        if(content is null)return null;return new Border{Margin=new(0,6,0,0),CornerRadius=new(Depth==1?0:8),Background=new SolidColorBrush(Windows.UI.Color.FromArgb(12,128,128,128)),Child=content};
    }
}
