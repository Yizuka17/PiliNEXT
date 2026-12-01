using System.Text.Json.Nodes;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using PiliPiliNEXT.Core;
using PiliPiliNEXT.Services;

namespace PiliPiliNEXT.Controls;

public sealed partial class ArticleBlockView
{
    // article/widgets/opus_content.dart::build para_type=6, preserving the original
    // horizontal 104x65 cover and source-specific labels/actions for each card type.
    private UIElement LinkCard(JsonNode? card)
    {
        TextBlock Label(string value,bool muted=false)
        {var text=new TextBlock{Text=value,FontSize=muted?13:14,TextWrapping=TextWrapping.Wrap};if(muted){text.MaxLines=2;text.TextTrimming=TextTrimming.CharacterEllipsis;ThemeBinding.Foreground(text,"PiliMutedBrush");}return text;}
        Grid Row(string cover,string title,IEnumerable<string> descriptions,bool fixedHeight=false,string duration="",bool showCover=true)
        {
            var row=new Grid{ColumnSpacing=10};row.ColumnDefinitions.Add(new(){Width=GridLength.Auto});row.ColumnDefinitions.Add(new(){Width=new(1,GridUnitType.Star)});
            if(showCover){var image=new Grid{Width=104,Height=65,CornerRadius=new(6)};image.Children.Add(new ViewportImage{Url=Json.ImageUrl(cover),DecodeWidth=208});if(duration.Length>0)image.Children.Add(new Border{Padding=new(3,1,3,1),CornerRadius=new(3),HorizontalAlignment=HorizontalAlignment.Right,VerticalAlignment=VerticalAlignment.Bottom,Margin=new(4),Background=new SolidColorBrush(Windows.UI.Color.FromArgb(160,0,0,0)),Child=new TextBlock{Text=duration,FontSize=11,Foreground=new SolidColorBrush(Microsoft.UI.Colors.White)}});row.Children.Add(image);}
            var labels=new StackPanel{Spacing=3};var heading=Label(title);if(fixedHeight){heading.MaxLines=2;heading.TextTrimming=TextTrimming.CharacterEllipsis;row.Height=65;}labels.Children.Add(heading);foreach(var description in descriptions)if(description.Length>0)labels.Children.Add(Label(description,true));Grid.SetColumn(labels,1);row.Children.Add(labels);return row;
        }
        Button Clickable(UIElement child,Action action)
        {var button=new Button{Content=child,Padding=new(8),CornerRadius=new(8),BorderThickness=new(0),HorizontalAlignment=HorizontalAlignment.Stretch,HorizontalContentAlignment=HorizontalAlignment.Stretch};ThemeBinding.Background(button,"PiliCardBrush");button.Click+=(_,_)=>action();return button;}
        var type=card.Str("type");JsonNode? data=null;UIElement? body=null;
        switch(type)
        {
            case "LINK_CARD_TYPE_UGC" when (card?["ugc"] is {} ugc):data=ugc;body=Row(ugc.Str("cover"),ugc.Str("title"),[ugc.Str("desc_second")]);break;
            case "LINK_CARD_TYPE_COMMON" when (card?["common"] is {} common):data=common;body=Row(common.Str("cover"),common.Str("title"),[common.Str("desc1"),common.Str("desc2")]);break;
            case "LINK_CARD_TYPE_LIVE" when (card?["live"] is {} live):data=live;body=Row(live.Str("cover"),live.Str("title"),[live.Str("desc_first"),live.Str("desc_second")]);break;
            case "LINK_CARD_TYPE_OPUS" when (card?["opus"] is {} opus):data=opus;body=Row(opus.Str("cover"),opus.Str("title"),[opus["author"].Str("name")+" · "+opus["stat"].Long("view")+"阅读"]);break;
            case "LINK_CARD_TYPE_MUSIC" when (card?["music"] is {} music):data=music;body=Row(music.Str("cover"),music.Str("title"),[music.Str("label")]);break;
            case "LINK_CARD_TYPE_EVA3_VIDEO" when (card?["eva3_video"]?["info"] is {} video):data=video;body=Row(video.Str("cover"),video.Str("title"),[string.Join("    ",video["stat_infos"].Items().Select(x=>x.Str("text")))],true,video["video_ts"].Str("duration_text"));break;
            case "LINK_CARD_TYPE_EVA3_OPUS" when (card?["eva3_opus"]?["info"] is {} enhanced):
                data=enhanced;var cover=enhanced["pics"].Items().FirstOrDefault().Str("src");body=Row(cover,enhanced.Str("title"),[string.Join(' ',new[]{enhanced.Str("badge"),enhanced.Str("author_name") is {Length:>0} name?"UP: "+name:"",enhanced.Str("view"),enhanced.Str("reply")}.Where(x=>x.Length>0))],true,showCover:cover.Length>0);break;
            case "LINK_CARD_TYPE_ITEM_NULL":return Clickable(Label(" "+card?["item_null"].Str("text")+": "+card.Str("oid")),()=>UnknownCardRequested?.Invoke(this,card.Str("oid")));
            case "LINK_CARD_TYPE_VOTE" when (card?["vote"] is {} vote):
            {
                var row=new Grid{ColumnSpacing=10};row.ColumnDefinitions.Add(new(){Width=GridLength.Auto});row.ColumnDefinitions.Add(new(){Width=new(1,GridUnitType.Star)});var icon=new Border{Width=70,Height=50,CornerRadius=new(6),Child=new FontIcon{Glyph="\uE26B",FontSize=24,FontFamily=(FontFamily)Application.Current.Resources["PiliMaterialIcons"]}};ThemeBinding.Background(icon,"PiliSelectedBrush");row.Children.Add(icon);var labels=new StackPanel{Spacing=3};labels.Children.Add(Label(vote.Str("desc")));labels.Children.Add(Label(vote.Long("join_num")+"人参与",true));Grid.SetColumn(labels,1);row.Children.Add(labels);return Clickable(row,()=>VoteRequested?.Invoke(this,vote.Long("vote_id",card.Long("oid"))));
            }
            case "LINK_CARD_TYPE_GOODS" when (card?["goods"] is {} goods):
            {
                var rows=new StackPanel{Spacing=8};foreach(var good in goods["items"].Items().Take(100)){var row=Row(good.Str("cover"),good.Str("name"),[good.Str("brief"),good.Str("price") is {Length:>0} price?price+"起":""]);rows.Children.Add(Clickable(row,()=>Link(good.Str("jump_url"))));}return rows;
            }
        }
        if(body is null)return Label("");return Clickable(body,()=>Link(data.Str("jump_url")));
    }
}
