using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Documents;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using PiliPiliNEXT.Core;
using PiliPiliNEXT.Services;

namespace PiliPiliNEXT.Controls;

public sealed record ReplyRequest(string Action,ReplyEntry Entry,object? Data=null);

// video/reply/widgets/reply_item_grpc.dart::ReplyItemGrpc and zan_grpc.dart.
public sealed class ReplyItemView:ContentControl
{
    public static readonly DependencyProperty ItemProperty=DependencyProperty.Register(nameof(Item),typeof(ReplyEntry),typeof(ReplyItemView),new PropertyMetadata(null,(s,_)=>((ReplyItemView)s).Render()));
    public ReplyEntry? Item{get=>(ReplyEntry?)GetValue(ItemProperty);set=>SetValue(ItemProperty,value);}
    public int ReplyLevel{get;set;}=1;
    public long UpMid{get;set;}
    public int MaximumLines{get;set;}=6;
    public bool ShowDecorate{get;set;}=true;
    public bool ShowMedal{get;set;}=true;
    public bool WordLinks{get;set;}
    public double? VideoDuration{get;set;}
    public bool Divider{get;set;}=true;
    public event EventHandler<ReplyRequest>? Requested;
    private readonly List<Button> _reactions=[];
    public ReplyItemView(){HorizontalContentAlignment=HorizontalAlignment.Stretch;}
    public void Refresh()=>Render();
    public void SetReactionBusy(bool value){foreach(var button in _reactions)button.IsEnabled=!value;}
    private void Request(string action,object? data=null,ReplyEntry? row=null){if((row??Item) is {} item)Requested?.Invoke(this,new(action,item,data));}
    private static TextBlock Label(string value,double size=14)=>new(){Text=value,FontSize=size,TextWrapping=TextWrapping.Wrap};
    private static Brush Color(long value)=>new SolidColorBrush(Windows.UI.Color.FromArgb(255,(byte)(value>>16),(byte)(value>>8),(byte)value));
    private static FontIcon Material(string glyph,int size=18)=>new(){Glyph=glyph,FontSize=size,FontFamily=(FontFamily)Application.Current.Resources["PiliMaterialIcons"]};
    private static FontIcon Awesome(string glyph,bool solid=false)=>new(){Glyph=glyph,FontSize=16,FontFamily=(FontFamily)Application.Current.Resources[solid?"PiliAwesomeSolid":"PiliAwesomeRegular"]};
    private FrameworkElement Avatar(ReplyAuthor author)
    {
        var pendant=ShowDecorate&&author.Pendant.Length>0;var face=new Grid{Width=34,Height=34};var picture=new PersonPicture{Width=pendant?28:34,Height=pendant?28:34};if(Uri.TryCreate(author.Face,UriKind.Absolute,out var uri))picture.ProfilePicture=new BitmapImage(uri){DecodePixelWidth=68};face.Children.Add(picture);
        if(pendant)face.Children.Add(new ViewportImage{Url=author.Pendant,DecodeWidth=100,Width=49,Height=49,HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center,IsHitTestVisible=false});
        UIElement? badge=null;if(author.OfficialType is 0 or 1)badge=new FontIcon{Glyph="\uE454",FontFamily=(FontFamily)Application.Current.Resources["PiliMaterialIcons"],FontSize=14,Foreground=Color(author.OfficialType==0?0xffcc00:0x40c4ff)};else if(author.OfficialType<0&&author.VipStatus>0)badge=new Image{Width=14,Height=14,Source=new SvgImageSource(new Uri("ms-appx:///Assets/big-vip.svg"))};
        if(badge is not null){var border=new Border{Width=14,Height=14,Child=badge,CornerRadius=new(7),HorizontalAlignment=HorizontalAlignment.Right,VerticalAlignment=VerticalAlignment.Bottom,IsHitTestVisible=false};ThemeBinding.Background(border,"ApplicationPageBackgroundThemeBrush");face.Children.Add(border);}return face;
    }
    private RichTextBlock Message(ReplyEntry entry,int maxLines=0,bool prefix=false)
    {
        var text=new RichTextBlock{FontSize=14,LineHeight=ReplyLevel==1?24.5:22.4,TextWrapping=TextWrapping.Wrap,TextTrimming=TextTrimming.CharacterEllipsis,MaxLines=maxLines,IsTextSelectionEnabled=false};var paragraph=new Paragraph();text.Blocks.Add(paragraph);
        void Link(string label,Action click){var link=new Hyperlink();link.Inlines.Add(new Run{Text=label});link.Click+=(_,_)=>click();paragraph.Inlines.Add(link);}
        if(prefix){Link(entry.Author.Name,()=>Request("user",entry.Mid,entry));paragraph.Inlines.Add(new Run{Text=entry.Root==entry.Parent?": ":" "});}
        if(entry.Flags.IsUpTop&&!prefix){var top=new Border{BorderThickness=new(1),CornerRadius=new(3),Padding=new(2,0,2,0),Child=Label("TOP",9)};ThemeBinding.BorderBrush(top,"AccentFillColorDefaultBrush");paragraph.Inlines.Add(new InlineUIContainer{Child=top});paragraph.Inlines.Add(new Run{Text=" "});}
        foreach(var span in ReplySpans.Build(entry.Flags.ShowTranslation&&entry.Translation is {} translated?translated:entry.Content,entry.Flags,WordLinks,VideoDuration))
        {
            switch(span.Kind)
            {
                case ReplySpanKind.Emote:var emote=new Button{Content=new ViewportImage{Url=span.Url,DecodeWidth=160},Width=span.Size,Height=span.Size,Padding=new(0),MinWidth=0,MinHeight=0,Background=null,BorderThickness=new(0)};ToolTipService.SetToolTip(emote,span.Text);emote.Click+=(_,_)=>Request("emote",span,entry);paragraph.Inlines.Add(new InlineUIContainer{Child=emote});break;
                case ReplySpanKind.Link:if(span.PrefixIcon.Length>0)paragraph.Inlines.Add(new InlineUIContainer{Child=new ViewportImage{Url=span.PrefixIcon,Height=19,Width=19,DecodeWidth=40}});Link(span.Text,()=>Request("link",span.Url,entry));break;
                case ReplySpanKind.Seek:Link(span.Text,()=>Request("seek",span.Seconds,entry));break;
                case ReplySpanKind.Vote:Link(span.Text,()=>Request("vote",span.Vote,entry));break;
                default:paragraph.Inlines.Add(new Run{Text=span.Text});break;
            }
        }
        return text;
    }
    private void Render()
    {
        _reactions.Clear();Content=null;if(Item is not {} item)return;var column=new StackPanel();Content=column;var body=new StackPanel{Padding=new(12,14,8,5)};column.Children.Add(body);
        var header=new Grid{ColumnSpacing=12};header.ColumnDefinitions.Add(new(){Width=new(34)});header.ColumnDefinitions.Add(new(){Width=new(1,GridUnitType.Star)});header.Children.Add(Avatar(item.Author));var identity=new StackPanel{Spacing=2};var names=new StackPanel{Orientation=Orientation.Horizontal,Spacing=6};var name=Label(item.Author.Name,13);name.MaxLines=1;name.TextTrimming=TextTrimming.CharacterEllipsis;ThemeBinding.Foreground(name,item.Author.VipStatus>0&&item.Author.VipType==2?"PiliVipBrush":"PiliMutedBrush");names.Children.Add(name);names.Children.Add(new SourceLevelBadge{Level=item.Author.Level,Senior=item.Author.Senior,VerticalAlignment=VerticalAlignment.Center});
        if(item.Mid==UpMid){var label=Label("UP",9);ThemeBinding.Foreground(label,"AccentTextFillColorPrimaryBrush");var up=new Border{Child=label,CornerRadius=new(3),Padding=new(2,0,2,0),VerticalAlignment=VerticalAlignment.Center};ThemeBinding.Background(up,"PiliSelectedBrush");names.Children.Add(up);}else if(ShowMedal&&item.Author.MedalLevel>0){var medalText=new TextBlock{FontSize=10,Foreground=Color(item.Author.MedalNameColor)};medalText.Inlines.Add(new Run{Text=item.Author.MedalName});medalText.Inlines.Add(new Run{Text=" "+item.Author.MedalLevel,FontWeight=Microsoft.UI.Text.FontWeights.Bold});names.Children.Add(new Border{Background=Color(item.Author.MedalColor),CornerRadius=new(6),Padding=new(6,1.5,6,1.5),Child=medalText,VerticalAlignment=VerticalAlignment.Center});}
        identity.Children.Add(names);void NameWidth(){if(identity.ActualWidth>0)name.MaxWidth=Math.Max(10,identity.ActualWidth-names.Children.OfType<FrameworkElement>().Skip(1).Sum(x=>x.DesiredSize.Width)-6*(names.Children.Count-1));}identity.SizeChanged+=(_,_)=>NameWidth();names.SizeChanged+=(_,_)=>NameWidth();var date=Label((ReplyLevel==0?DateTimeOffset.FromUnixTimeSeconds(item.Created).LocalDateTime.ToString("yyyy-MM-dd HH:mm:ss"):SourceDate.Format(item.Created))+(item.Flags.Location.Length>0?" • "+item.Flags.Location:""),11);date.MaxLines=1;date.TextTrimming=TextTrimming.CharacterEllipsis;ThemeBinding.Foreground(date,"PiliMutedBrush");identity.Children.Add(date);Grid.SetColumn(identity,1);header.Children.Add(identity);
        var member=new Button{Content=header,Padding=new(0),MinHeight=34,BorderThickness=new(0),Background=null,HorizontalAlignment=HorizontalAlignment.Stretch,HorizontalContentAlignment=HorizontalAlignment.Stretch};member.Click+=(_,_)=>Request("user",item.Mid);body.Children.Add(member);
        var message=Message(item,ReplyLevel==1?Math.Max(0,MaximumLines):0);message.Margin=new(ReplyLevel==0?6:45,10,6,0);body.Children.Add(message);var expand=new Button{Content="展开",Visibility=Visibility.Collapsed,Background=null,BorderThickness=new(0),Padding=new(0),MinHeight=28,Margin=new(45,0,6,0)};ThemeBinding.Foreground(expand,"AccentTextFillColorPrimaryBrush");message.IsTextTrimmedChanged+=(_,_)=>expand.Visibility=message.IsTextTrimmed?Visibility.Visible:Visibility.Collapsed;expand.Click+=(_,_)=>{message.MaxLines=0;expand.Visibility=Visibility.Collapsed;};body.Children.Add(expand);
        if(item.Content.Pictures.Count>0){var gallery=new SourceImageGridView(item.Content.Pictures){Margin=new(ReplyLevel==0?6:45,0,6,4)};gallery.ImageRequested+=(_,selection)=>Request("images",selection);body.Children.Add(gallery);}
        if(ReplyLevel!=0)
        {
            var actions=new Grid{Margin=new(36,4,5,0)};actions.ColumnDefinitions.Add(new(){Width=GridLength.Auto});actions.ColumnDefinitions.Add(new(){Width=new(1,GridUnitType.Star)});actions.ColumnDefinitions.Add(new(){Width=GridLength.Auto});
            var left=new StackPanel{Orientation=Orientation.Horizontal,Spacing=2};actions.Children.Add(left);Button Small(string title,string action,string? glyph=null){var row=new StackPanel{Orientation=Orientation.Horizontal,Spacing=3};if(glyph is not null)row.Children.Add(Material(glyph));row.Children.Add(Label(title,12));var button=new Button{Content=row,Padding=new(0),MinWidth=0,MinHeight=32,BorderThickness=new(0),Background=null};ThemeBinding.Foreground(button,"PiliMutedBrush");Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(button,title);button.Click+=(_,_)=>Request(action);return button;}
            left.Children.Add(Small("回复","reply","\uE15E"));if(item.Flags.TranslationSwitch==2)left.Children.Add(Small(item.Flags.ShowTranslation?"原文":"翻译","translate","\uE8E2"));else if(item.Flags.Labels.Count>0){var labels=Label(string.Join("  ",item.Flags.Labels),12);ThemeBinding.Foreground(labels,"AccentTextFillColorPrimaryBrush");left.Children.Add(labels);}
            if(ReplyLevel==2&&Divider&&item.Id!=item.Dialog)left.Children.Add(Small("查看对话","dialog"));else if(ReplyLevel==3&&item.Parent!=item.Root)left.Children.Add(Small("跳转回复","locate-parent"));
            var reactions=new StackPanel{Orientation=Orientation.Horizontal,Spacing=5};Grid.SetColumn(reactions,2);actions.Children.Add(reactions);
            foreach(var dislike in new[]{true,false}){var selected=item.Flags.Action==(dislike?2:1);var row=new StackPanel{Orientation=Orientation.Horizontal,Spacing=4};row.Children.Add(Awesome(dislike?"\uF165":"\uF164",selected));if(!dislike)row.Children.Add(Label(Json.Count(item.Likes),12));var button=new Button{Content=row,Padding=new(0),MinHeight=32,MinWidth=dislike?40:32,Background=null,BorderThickness=new(0)};ThemeBinding.Foreground(button,selected?"AccentTextFillColorPrimaryBrush":"PiliMutedBrush");Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(button,dislike?"点踩":"点赞");var action=dislike?"dislike":"like";button.Click+=(_,_)=>Request(action);reactions.Children.Add(button);_reactions.Add(button);}body.Children.Add(actions);
        }
        if(ReplyLevel==1&&item.ChildCount>0)
        {
            var children=new StackPanel();var box=new Border{Child=children,CornerRadius=new(6),Margin=new(42,5,4,12)};ThemeBinding.Background(box,"PiliCardBrush");body.Children.Add(box);
            foreach(var child in item.Replies){var text=Message(child,2,true);var preview=new Border{Child=text,Padding=new(8,5,8,5)};preview.Tapped+=(_,args)=>{Request("thread",child.Id);args.Handled=true;};preview.RightTapped+=(_,args)=>{Request("more",null,child);args.Handled=true;};children.Children.Add(preview);}
            if(item.Replies.Count<item.ChildCount){var more=new Button{Content=(item.Flags.UpReplied?"UP主等人 ":"")+"共"+item.ChildCount+"条回复",FontSize=12,Padding=new(8,5,8,8),MinHeight=28,MinWidth=0,Background=null,BorderThickness=new(0),HorizontalAlignment=HorizontalAlignment.Stretch,HorizontalContentAlignment=HorizontalAlignment.Left};ThemeBinding.Foreground(more,"AccentTextFillColorPrimaryBrush");more.Click+=(_,_)=>Request("thread");children.Children.Add(more);}
        }
        if(Divider)column.Children.Add(new Border{Height=.3,Margin=new(55,0,15,0),Background=new SolidColorBrush(Windows.UI.Color.FromArgb(20,128,128,128))});
        body.Tapped+=(_,args)=>{if(ReplyLevel!=1)return;var origin=args.OriginalSource as DependencyObject;while(origin is not null&&origin!=body){if(origin is ButtonBase)return;origin=VisualTreeHelper.GetParent(origin);}Request("thread");args.Handled=true;};body.RightTapped+=(_,args)=>{Request("more");args.Handled=true;};body.Holding+=(_,args)=>{if(args.HoldingState==Microsoft.UI.Input.HoldingState.Started){Request("more");args.Handled=true;}};
    }
}
