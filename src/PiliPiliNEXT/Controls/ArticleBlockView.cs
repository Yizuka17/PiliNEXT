using System.Text.Json.Nodes;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Documents;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using PiliPiliNEXT.Core;
using PiliPiliNEXT.Services;

namespace PiliPiliNEXT.Controls;

// article/widgets/opus_content.dart: native rich paragraphs, recycled with their ListView container.
public sealed partial class ArticleBlockView:ContentControl
{
    public static readonly DependencyProperty SourceProperty=DependencyProperty.Register(nameof(Source),typeof(JsonNode),typeof(ArticleBlockView),new PropertyMetadata(null,(sender,args)=>((ArticleBlockView)sender).Render()));
    public JsonNode? Source{get=>(JsonNode?)GetValue(SourceProperty);set=>SetValue(SourceProperty,value);}
    public event EventHandler<string>? LinkRequested;
    public event EventHandler<long>? VoteRequested;
    public event EventHandler<string>? UnknownCardRequested;
    public string ContentId{get;set;}="";
    public ArticleBlockView(){HorizontalContentAlignment=HorizontalAlignment.Stretch;Padding=new(0,5,0,5);}
    private void Link(string url)=>LinkRequested?.Invoke(this,url);
    private Image Picture(string url,double width=0,double height=0)
    {var image=new Image{Stretch=Stretch.Uniform,HorizontalAlignment=HorizontalAlignment.Center};if(Uri.TryCreate(Json.ImageUrl(url),UriKind.Absolute,out var uri))image.Source=new BitmapImage(uri){DecodePixelWidth=1024};if(width>0)image.MaxWidth=width;if(height>0)image.MaxHeight=height;return image;}
    private void Nodes(InlineCollection inlines,IEnumerable<JsonNode> nodes)
    {
        foreach(var node in nodes.Take(2000))
        {
            var word=node["word"];var rich=node["rich"];var style=word?["style"]??rich?["style"];var text=word.Str("words",rich.Str("text",rich.Str("orig_text",node["formula"].Str("latex_content"))));
            if(rich is not null&&rich.Str("type")=="RICH_TEXT_NODE_TYPE_EMOJI"&&rich["emoji"].Str("icon_url",rich["emoji"].Str("url")) is {Length:>0} emoji){var size=Math.Clamp(rich["emoji"].Double("size",1)*20,12,80);inlines.Add(new InlineUIContainer{Child=Picture(emoji,size,size)});continue;}
            var run=new Run{Text=text};if(word is not null){var size=word.Double("font_size");run.FontSize=Math.Clamp(size>0?size:word.Str("font_level")=="small"?13:16,8,72);}
            if(style?["bold"]?.GetValue<bool>()==true)run.FontWeight=Microsoft.UI.Text.FontWeights.Bold;if(style?["italic"]?.GetValue<bool>()==true)run.FontStyle=Windows.UI.Text.FontStyle.Italic;if(style?["strikethrough"]?.GetValue<bool>()==true)run.TextDecorations=Windows.UI.Text.TextDecorations.Strikethrough;
            if(word.Str("color").TrimStart('#') is {Length:6} hex&&uint.TryParse(hex,System.Globalization.NumberStyles.HexNumber,null,out var color)&&color is not (0 or 0xffffff))run.Foreground=new SolidColorBrush(Windows.UI.Color.FromArgb(255,(byte)(color>>16),(byte)(color>>8),(byte)color));
            if(rich.Str("jump_url") is {Length:>0} url){var link=new Hyperlink();link.Inlines.Add(run);link.Click+=(_,_)=>Link(url);inlines.Add(link);}else if(rich.Str("type")=="RICH_TEXT_NODE_TYPE_AT"&&rich.Str("rid") is {Length:>0} mid){var link=new Hyperlink();link.Inlines.Add(run);link.Click+=(_,_)=>Link("https://space.bilibili.com/"+mid);inlines.Add(link);}else inlines.Add(run);
        }
    }
    private RichTextBlock Text(JsonNode? data,bool heading=false)
    {var rich=new RichTextBlock{IsTextSelectionEnabled=true,TextWrapping=TextWrapping.Wrap,FontSize=heading?20:16,LineHeight=26};if(heading)rich.FontWeight=Microsoft.UI.Text.FontWeights.Bold;var paragraph=new Paragraph();Nodes(paragraph.Inlines,data?["nodes"].Items()??[]);rich.Blocks.Add(paragraph);return rich;}
    private UIElement Build(JsonNode data,int depth=0)
    {
        if(depth>12)return new TextBlock();var type=data.Long("para_type");
        switch(type)
        {
            case 1:return Text(data["text"]);
            case 2:
            {
                var row=new StackPanel{Spacing=8};foreach(var pic in data["pic"]?["pics"].Items().Take(24)??[]){var url=Json.ImageUrl(pic.Str("url"));var image=Picture(url);var button=new Button{Content=image,Padding=new(0),Background=null,BorderThickness=new(0),HorizontalContentAlignment=HorizontalAlignment.Stretch,HorizontalAlignment=HorizontalAlignment.Stretch};button.Click+=(_,_)=>Link(url);row.Children.Add(button);}return row;
            }
            case 3:if(data["line"]?["pic"] is {} line)return Picture(line.Str("url"));return new Border{Height=1,Margin=new(0,8,0,8),Background=(Brush)Application.Current.Resources["DividerStrokeColorDefaultBrush"]};
            case 4:
            {
                var quote=new StackPanel{Spacing=5};if(data["text"] is {} text)quote.Children.Add(Text(text));foreach(var child in data["blockquote"]?["children"].Items().Take(100)??[])quote.Children.Add(Build(child,depth+1));var frame=new Border{BorderThickness=new(3,0,0,0),Padding=new(8,4,4,4),Child=quote};ThemeBinding.BorderBrush(frame,"PiliMutedBrush");return frame;
            }
            case 5:
            {
                var list=new StackPanel{Spacing=6};var number=0;foreach(var entry in data["list"]?["items"].Items().Take(200)??[]){number++;var text=Text(entry);((Paragraph)text.Blocks[0]).Inlines.Insert(0,new Run{Text=data["list"].Long("style")==1?number+". ":"• "});text.Margin=new(Math.Clamp(entry.Long("level"),0,8)*12,0,0,0);list.Children.Add(text);}foreach(var group in data["list"]?["children"].Items().Take(100)??[])foreach(var child in group["children"].Items().Take(100))list.Children.Add(Build(child,depth+1));return list;
            }
            case 7:return new Border{Background=(Brush)Application.Current.Resources["PiliCardBrush"],CornerRadius=new(6),Padding=new(12),Child=new TextBlock{Text=data["code"].Str("content"),FontFamily=new("Cascadia Mono"),FontSize=13,IsTextSelectionEnabled=true,TextWrapping=TextWrapping.Wrap}};
            case 8:return Text(data["heading"],true);
            case 6:return LinkCard(data["link_card"]?["card"]);
            default:return new TextBlock{Text=data["text"].Str("text"),TextWrapping=TextWrapping.Wrap};
        }
    }
    private void Render(){Content=Source is {} node?Build(node):null;if(Content is RichTextBlock text&&Source.Long("align")==1)text.TextAlignment=TextAlignment.Center;}
}
