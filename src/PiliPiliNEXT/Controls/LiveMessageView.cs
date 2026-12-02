using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Documents;
using Microsoft.UI.Xaml.Media;
using PiliPiliNEXT.Core;
namespace PiliPiliNEXT.Controls;

// Rows are created by the virtualizing ListView template, not by the socket.
public sealed class LiveMessageView:UserControl
{
    public static readonly DependencyProperty ShowMedalProperty=DependencyProperty.Register(nameof(ShowMedal),typeof(bool),typeof(LiveMessageView),new PropertyMetadata(true,(d,e)=>((LiveMessageView)d).Rebuild()));
    public bool ShowMedal{get=>(bool)GetValue(ShowMedalProperty);set=>SetValue(ShowMedalProperty,value);}
    public event EventHandler<LiveEvent>? SenderRequested;
    public event EventHandler<LiveReply>? ReplyRequested;
    public LiveMessageView(){HorizontalContentAlignment=HorizontalAlignment.Stretch;DataContextChanged+=(_,_)=>Rebuild();}
    private static SolidColorBrush Brush(uint c)=>new(Windows.UI.Color.FromArgb((byte)(c>>24),(byte)(c>>16),(byte)(c>>8),(byte)c));
    private static Run RunOf(string text,Brush? brush=null){var run=new Run{Text=text};if(brush is not null)run.Foreground=brush;return run;}
    private static Border MedalBadge(LiveMedal medal)=>new(){CornerRadius=new(3),Padding=new(4,1,4,1),Margin=new(0,0,4,0),Background=Brush(medal.Background),Child=new TextBlock{Text=medal.Name+" "+medal.Level,Foreground=Brush(medal.Foreground),FontSize=11}};
    private void Rebuild()
    {
        if(DataContext is not LiveEvent item){Content=null;return;}
        if(item.Paid is {} paid)
        {
            var body=new StackPanel{Spacing=6,Padding=new(8)};
            var top=new StackPanel{Orientation=Orientation.Horizontal,Spacing=6};
            if(paid.Face.Length>0)top.Children.Add(new ViewportImage{Url=paid.Face,Width=32,Height=32,DecodeWidth=64,CornerRadius=new(16)});
            var names=new StackPanel{Spacing=2};var nameButton=new Button{Content=item.Name,Foreground=Brush(0xFF172335),FontSize=13,Padding=new(0),BorderThickness=new(0),Background=new SolidColorBrush(Microsoft.UI.Colors.Transparent)};nameButton.Click+=(_,_)=>SenderRequested?.Invoke(this,item);names.Children.Add(nameButton);
            names.Children.Add(new TextBlock{Text="CN¥ "+paid.Price,Foreground=Brush(paid.PriceColor),FontWeight=Microsoft.UI.Text.FontWeights.SemiBold,FontSize=12});top.Children.Add(names);
            if(ShowMedal&&item.Medal is {} medal)top.Children.Add(MedalBadge(medal));body.Children.Add(top);
            var message=new Border{Background=Brush(paid.Bottom),CornerRadius=new(5),Padding=new(8),Child=new TextBlock{Text=item.Text,Foreground=Brush(paid.FontColor),TextWrapping=TextWrapping.Wrap,FontSize=14}};body.Children.Add(message);
            Content=new Border{CornerRadius=new(7),Background=Brush(paid.Background),Margin=new(4,3,4,3),Child=body};return;
        }
        var rich=new RichTextBlock{FontSize=14,TextWrapping=TextWrapping.Wrap,Margin=new(4,2,4,2)};
        var paragraph=new Paragraph();
        if(ShowMedal&&item.Medal is {} m)paragraph.Inlines.Add(new InlineUIContainer{Child=MedalBadge(m)});
        if(item.Name.Length>0){if(item.Mid>0){var link=new Hyperlink{Foreground=Brush(0xFF8299C0),UnderlineStyle=UnderlineStyle.None};link.Inlines.Add(RunOf(item.Name+"： "));link.Click+=(_,_)=>SenderRequested?.Invoke(this,item);paragraph.Inlines.Add(link);}else paragraph.Inlines.Add(RunOf(item.Name+"： ",Brush(0xFF8299C0)));}
        if(item.Reply is {} reply&&reply.Name.Length>0){var link=new Hyperlink{Foreground=Brush(0xFF6096E3),UnderlineStyle=UnderlineStyle.None};link.Inlines.Add(RunOf("@"+reply.Name+" "));link.Click+=(_,_)=>ReplyRequested?.Invoke(this,reply);paragraph.Inlines.Add(link);}
        foreach(var part in LiveRich.Parts(item))
        {
            if(part.Emote is not {} emote){paragraph.Inlines.Add(RunOf(part.Text));continue;}
            var scale=item.UniqueEmote is not null?Math.Min(1,54/Math.Max(emote.Width,emote.Height)):Math.Min(1,28/Math.Max(emote.Width,emote.Height));
            var image=new ViewportImage{Url=emote.Url,Width=Math.Max(8,emote.Width*scale),Height=Math.Max(8,emote.Height*scale),DecodeWidth=(int)Math.Clamp(emote.Width,32,256)};
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(image,part.Text);
            paragraph.Inlines.Add(new InlineUIContainer{Child=image});
        }
        rich.Blocks.Add(paragraph);Content=rich;
    }
}
