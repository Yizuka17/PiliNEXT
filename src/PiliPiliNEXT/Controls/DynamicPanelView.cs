using System.Text.Json.Nodes;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using PiliPiliNEXT.Core;
using PiliPiliNEXT.Services;

namespace PiliPiliNEXT.Controls;

public sealed record DynamicRequest(string Action,DynamicEntry Entry,object? Data=null);

// dynamics/widgets/{dynamic_panel,author_panel,content_panel,video_panel,action_panel}.dart.
public sealed partial class DynamicPanelView:ContentControl
{
    public static readonly DependencyProperty ItemProperty=DependencyProperty.Register(nameof(Item),typeof(DynamicEntry),typeof(DynamicPanelView),new PropertyMetadata(null,(sender,_)=>((DynamicPanelView)sender).Render()));
    public DynamicEntry? Item{get=>(DynamicEntry?)GetValue(ItemProperty);set=>SetValue(ItemProperty,value);}
    public bool IsDetail{get;set;}
    public bool ShowDispute{get;set;}
    public bool ShowInteraction{get;set;}=true;
    public int Depth{get;set;}=1;
    public event EventHandler<DynamicRequest>? Requested;
    private Button? _like,_forward,_comment;
    public DynamicPanelView(){HorizontalContentAlignment=HorizontalAlignment.Stretch;}
    public void ApplyOptions(bool dispute,bool interaction,bool decorate=true){if(ShowDispute==dispute&&ShowInteraction==interaction&&ShowDecorate==decorate)return;ShowDispute=dispute;ShowInteraction=interaction;ShowDecorate=decorate;Render();}
    public void SetLikeBusy(bool busy){if(_like is not null)_like.IsEnabled=!busy;}
    public void RefreshAdditional()=>Render();
    private void Request(string action,object? data=null){if(Item is {} item)Requested?.Invoke(this,new(action,item,data));}
    private static Brush Brush(string key)=>(Brush)Application.Current.Resources[key];
    private static TextBlock Text(string text,double size=14)=>new(){Text=text,FontSize=size,TextWrapping=TextWrapping.Wrap};
    private static Image Picture(string url,int decode=640){var image=new Image{Stretch=Stretch.UniformToFill};if(Uri.TryCreate(Json.ImageUrl(url),UriKind.Absolute,out var uri))image.Source=new BitmapImage(uri){DecodePixelWidth=decode};return image;}
    private static FontIcon Icon(string glyph,int size=18)=>new(){Glyph=glyph,FontSize=size,FontFamily=(FontFamily)Application.Current.Resources["PiliMaterialIcons"]};
    private Button Action(string glyph,string name,Action run)
    {var button=new Button{Content=Icon(glyph),Background=null,BorderThickness=new(0),HorizontalAlignment=HorizontalAlignment.Stretch,Padding=new(8),MinHeight=44};Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(button,name);button.Click+=(_,_)=>run();return button;}
    public void RefreshStats()
    {
        if(Item is not {} item)return;var stats=item.Modules?["module_stat"];
        void Set(Button? button,string key,string glyph,string fallback)
        {if(button is null)return;var stat=stats?[key];var row=new StackPanel{Orientation=Orientation.Horizontal,Spacing=8,HorizontalAlignment=HorizontalAlignment.Center};row.Children.Add(new FontIcon{Glyph=glyph,FontSize=16,FontFamily=(FontFamily)Application.Current.Resources[key=="like"&&stat.Bool("status")?"PiliAwesomeSolid":"PiliAwesomeRegular"]});row.Children.Add(Text(stat?["count"] is not null?Json.Count(stat.Long("count")):fallback,13));button.Content=row;ThemeBinding.Foreground(button,key=="like"&&stat.Bool("status")?"AccentTextFillColorPrimaryBrush":"PiliMutedBrush");}
        Set(_forward,"forward","\uF14D","转发");Set(_comment,"comment","\uF075","评论");Set(_like,"like","\uF164","点赞");
    }
    private void Render()
    {
        Content=null;_like=_forward=_comment=null;if(Item is not {} item||item.Raw?.Bool("visible",true)==false)return;
        if(HeaderOnly){Content=AuthorHeader(item);return;}
        var body=new StackPanel{Spacing=0};var root=new Border{Child=body,BorderThickness=new(0,0,0,IsDetail?0:8),BorderBrush=new SolidColorBrush(Windows.UI.Color.FromArgb(13,128,128,128))};Content=root;
        body.Children.Add(AuthorHeader(item));
        if(ShowDispute&&item.Modules?["module_dispute"] is {} dispute){var warning=new Button{Content=Text(dispute.Str("title",dispute.Str("desc")),12),HorizontalAlignment=HorizontalAlignment.Stretch,Margin=new(12,0,12,6)};warning.Click+=(_,_)=>Request("link",dispute.Str("jump_url"));body.Children.Add(warning);}
        var dynamic=item.Modules?["module_dynamic"];var major=item.Major;
        if(dynamic?["topic"] is {} topic){var label=new Button{Content=Text("# "+topic.Str("name"),15),Padding=new(0),Margin=new(12,0,12,6),Background=null,BorderThickness=new(0)};ThemeBinding.Foreground(label,"AccentTextFillColorPrimaryBrush");label.Click+=(_,_)=>Request("topic",topic);body.Children.Add(label);}
        var desc=dynamic?["desc"]??major?["opus"]?["summary"];var nodes=new JsonArray();
        if(major?["opus"].Str("title") is {Length:>0} title)nodes.Add(new JsonObject{["word"]=new JsonObject{["words"]=title+"\n",["font_size"]=IsDetail?16:15,["style"]=new JsonObject{["bold"]=true}}});
        foreach(var node in desc?["rich_text_nodes"].Items()??[]){if(node.Str("type")=="RICH_TEXT_NODE_TYPE_TEXT")nodes.Add(new JsonObject{["word"]=new JsonObject{["words"]=node.Str("text"),["font_size"]=IsDetail?16:15}});else nodes.Add(new JsonObject{["rich"]=node.DeepClone()});}
        if(nodes.Count==0&&item.Content.Length>0)nodes.Add(new JsonObject{["word"]=new JsonObject{["words"]=item.Content,["font_size"]=IsDetail?16:15}});
        if(nodes.Count>0){var content=new ArticleBlockView{Margin=new(12,0,12,6),Source=new JsonObject{["para_type"]=1,["text"]=new JsonObject{["nodes"]=nodes}}};content.LinkRequested+=(_,url)=>Request("link",url);if(content.Content is RichTextBlock text){text.IsTextSelectionEnabled=IsDetail;text.MaxLines=IsDetail?0:6;text.FontSize=IsDetail?16:15;}body.Children.Add(content);}
        var pics=(major?["opus"]?["pics"]??major?["draw"]?["items"]).Items().ToList();if(pics.Count>0)body.Children.Add(Pictures(pics));
        if(item.Video is {} video)
        {
            var videoPanel=new StackPanel{Spacing=6,Margin=new(12,0,12,0)};var cover=new Grid{CornerRadius=new(8)};cover.Children.Add(Picture(video.Cover));cover.SizeChanged+=(_,args)=>cover.Height=args.NewSize.Width/1.6;
            var info=new Grid{Height=70,VerticalAlignment=VerticalAlignment.Bottom,Background=new LinearGradientBrush{StartPoint=new(0,0),EndPoint=new(0,1),GradientStops={new(){Color=Windows.UI.Color.FromArgb(0,0,0,0),Offset=0},new(){Color=Windows.UI.Color.FromArgb(140,0,0,0),Offset=1}}}};var stats=Text((video.Duration.Length>0?video.Duration+"  ":"")+(video.RoomId>0?video.Stats:video.Stats+"播放  "+video.DanmakuCount+"弹幕"),12);stats.Foreground=new SolidColorBrush(Microsoft.UI.Colors.White);stats.VerticalAlignment=VerticalAlignment.Bottom;stats.Margin=new(10,0,58,8);info.Children.Add(stats);var play=Icon("\uE037",46);play.Foreground=new SolidColorBrush(Microsoft.UI.Colors.White);play.HorizontalAlignment=HorizontalAlignment.Right;play.Margin=new(0,0,8,4);play.VerticalAlignment=VerticalAlignment.Bottom;info.Children.Add(play);cover.Children.Add(info);videoPanel.Children.Add(cover);var videoTitle=Text(video.Title);videoTitle.FontWeight=Microsoft.UI.Text.FontWeights.Bold;videoTitle.MaxLines=IsDetail?0:1;videoTitle.TextTrimming=TextTrimming.CharacterEllipsis;videoPanel.Children.Add(videoTitle);var button=new Button{Content=videoPanel,Padding=new(0),Background=null,BorderThickness=new(0),HorizontalContentAlignment=HorizontalAlignment.Stretch,HorizontalAlignment=HorizontalAlignment.Stretch};button.Click+=(_,_)=>Request("play",video);body.Children.Add(button);
        }
        if(item.Raw?["orig"] is {} original&&Depth<3){var nested=new DynamicPanelView{Depth=Depth+1,IsDetail=IsDetail,ShowInteraction=false,ShowDispute=ShowDispute,ShowDecorate=ShowDecorate,Item=DynamicEntry.From(original),Margin=new(12,6,12,6)};nested.Requested+=(_,args)=>Requested?.Invoke(nested,args);body.Children.Add(new Border{Background=new SolidColorBrush(Windows.UI.Color.FromArgb(10,128,128,128)),Child=nested});}
        if(dynamic?["additional"] is {} additional&&Additional(additional) is {} attachment)body.Children.Add(attachment);
        if(major?["none"].Str("tips") is {Length:>0} tip)body.Children.Add(new TextBlock{Text=tip,Margin=new(12,0,12,6),Foreground=Brush("PiliMutedBrush")});
        if(ShowInteraction&&item.Modules?["module_interaction"]?["items"] is JsonArray interactions)foreach(var interaction in interactions.Items())body.Children.Add(new TextBlock{Text=interaction["desc"].Str("text"),Margin=new(12,2,12,2),FontSize=12,TextWrapping=TextWrapping.Wrap});
        if(!IsDetail&&Depth==1){var actions=new Grid{Margin=new(0,2,0,0)};for(var i=0;i<3;i++)actions.ColumnDefinitions.Add(new(){Width=new(1,GridUnitType.Star)});_forward=Action("\uE80D","转发",()=>Request("repost"));_comment=Action("\uE0B9","评论",()=>Request("comments"));_like=Action("\uE8DC","点赞",()=>Request("like"));actions.Children.Add(_forward);Grid.SetColumn(_comment,1);actions.Children.Add(_comment);Grid.SetColumn(_like,2);actions.Children.Add(_like);body.Children.Add(actions);RefreshStats();}
        if(item.Modules?["module_fold"] is {} fold){var unfold=new Button{Content=Text(fold.Str("statement"),12),HorizontalAlignment=HorizontalAlignment.Stretch,Margin=new(12,0,12,0)};unfold.Click+=(_,_)=>Request("unfold",fold);body.Children.Add(unfold);}
        root.Tapped+=(_,args)=>{var origin=args.OriginalSource as DependencyObject;while(origin is not null&&origin!=root){if(origin is ButtonBase)return;origin=VisualTreeHelper.GetParent(origin);}Request("detail");args.Handled=true;};
    }
    private UIElement Pictures(List<JsonNode> pictures)
    {
        var canvas=new Canvas{Margin=new(12,0,12,6),MaxWidth=525,HorizontalAlignment=HorizontalAlignment.Stretch};var buttons=new List<Button>();
        foreach(var picture in pictures)
        {var url=Json.ImageUrl(picture.Str("url",picture.Str("src")));var button=new Button{Content=new ViewportImage{Url=url,DecodeWidth=480},Padding=new(0),BorderThickness=new(0),Background=null,CornerRadius=new(6),HorizontalContentAlignment=HorizontalAlignment.Stretch,VerticalContentAlignment=VerticalAlignment.Stretch};button.Click+=(_,_)=>Request("image",url);canvas.Children.Add(button);buttons.Add(button);}
        void Layout(double available)
        {if(available<=0)return;var width=Math.Min(525,available);var cell=(width-10)/3;var height=cell;if(buttons.Count==2)cell=height=(width-5)/2;if(buttons.Count==1){var w=Math.Max(1,pictures[0].Double("width",1));var h=Math.Max(1,pictures[0].Double("height",1));cell=w/h>1.45?width:w/h>=1||h/w<1.5?cell*2:cell*1.5;if(w!=1)cell=Math.Min(cell,w);height=cell*Math.Min(h/w,2.6);}var columns=buttons.Count==4?2:3;for(var i=0;i<buttons.Count;i++){buttons[i].Width=cell;buttons[i].Height=height;Canvas.SetLeft(buttons[i],i%columns*(cell+5));Canvas.SetTop(buttons[i],i/columns*(height+5));}canvas.Height=(int)Math.Ceiling(buttons.Count/(double)columns)*(height+5)-5;}
        canvas.SizeChanged+=(_,args)=>Layout(args.NewSize.Width);return canvas;
    }
}
