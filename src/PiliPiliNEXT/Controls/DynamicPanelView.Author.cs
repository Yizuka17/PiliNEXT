using System.Text.Json.Nodes;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using PiliPiliNEXT.Core;
using PiliPiliNEXT.Services;

namespace PiliPiliNEXT.Controls;

public sealed partial class DynamicPanelView
{
    public bool HeaderOnly{get;set;}
    public bool ShowDecorate{get;set;}=true;
    // dynamics/widgets/author_panel.dart::build and PendantAvatar::build.
    private FrameworkElement AuthorHeader(DynamicEntry item)
    {
        var author=item.Modules?["module_author"];var header=new Grid{Margin=HeaderOnly?new(0):new(12,12,12,6),ColumnSpacing=8};header.ColumnDefinitions.Add(new(){Width=new(1,GridUnitType.Star)});header.ColumnDefinitions.Add(new(){Width=GridLength.Auto});header.ColumnDefinitions.Add(new(){Width=GridLength.Auto});
        var pendant=author?["pendant"].Str("image")??"";var decorated=ShowDecorate&&pendant.Length>0;var face=new Grid{Width=40,Height=40};var avatar=new PersonPicture{Width=decorated?34:40,Height=decorated?34:40};if(Uri.TryCreate(item.Face,UriKind.Absolute,out var faceUri))avatar.ProfilePicture=new Microsoft.UI.Xaml.Media.Imaging.BitmapImage(faceUri){DecodePixelWidth=80};face.Children.Add(avatar);
        if(decorated)face.Children.Add(new ViewportImage{Url=Json.ImageUrl(pendant),DecodeWidth=120,Width=59.5,Height=59.5,IsHitTestVisible=false,HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center});
        var identity=new StackPanel{Spacing=2,VerticalAlignment=VerticalAlignment.Center};var name=Text(item.Author);name.MaxLines=1;name.TextTrimming=TextTrimming.CharacterEllipsis;if(author?["vip"].Long("status")>0&&author?["vip"].Long("type")==2)ThemeBinding.Foreground(name,"PiliVipBrush");identity.Children.Add(name);
        var publication=new StackPanel{Orientation=Orientation.Horizontal,Spacing=5};var date=Text((author?["pub_ts"] is not null?SourceDate.Format(author.Long("pub_ts")):item.Date)+(author.Str("pub_action") is {Length:>0} action?" "+action:""),12);ThemeBinding.Foreground(date,"PiliMutedBrush");publication.Children.Add(date);if(author.Str("badge_text") is {Length:>0} badge){var label=Text(badge,12);ThemeBinding.Foreground(label,"AccentTextFillColorPrimaryBrush");publication.Children.Add(label);}identity.Children.Add(publication);
        var person=new Grid{ColumnSpacing=10};person.ColumnDefinitions.Add(new(){Width=GridLength.Auto});person.ColumnDefinitions.Add(new(){Width=new(1,GridUnitType.Star)});person.Children.Add(face);Grid.SetColumn(identity,1);person.Children.Add(identity);
        FrameworkElement member=person;if(author.Str("type")=="AUTHOR_TYPE_NORMAL"){var button=new Button{Content=person,Padding=new(0),Background=null,BorderThickness=new(0),HorizontalContentAlignment=HorizontalAlignment.Stretch};button.Click+=(_,_)=>Request("user",item.AuthorId);member=button;}
        if(!IsDetail&&item.Modules?["module_tag"].Str("text") is {Length:>0} tag)
        {var label=Text(tag,12);ThemeBinding.Foreground(label,"AccentTextFillColorPrimaryBrush");var border=new Border{Child=label,Padding=new(4,2,4,2),BorderThickness=new(1.25),CornerRadius=new(4),VerticalAlignment=VerticalAlignment.Center};ThemeBinding.BorderBrush(border,"AccentFillColorDefaultBrush");Grid.SetColumn(border,1);header.Children.Add(border);}
        else if(author?["decorate"] is {} decoration)
        {
            var decoratedHeader=new Grid();var picture=Picture(decoration.Str("card_url"),320);picture.Height=32;picture.MaxWidth=160;picture.Stretch=Stretch.Uniform;picture.HorizontalAlignment=HorizontalAlignment.Right;picture.VerticalAlignment=VerticalAlignment.Center;picture.IsHitTestVisible=false;decoratedHeader.Children.Add(picture);
            if(decoration["fan"].Str("num_str") is {Length:>0} number){var digits=Text(number,11);digits.FontFamily=(FontFamily)Application.Current.Resources["PiliDigitalNumbers"];digits.HorizontalAlignment=HorizontalAlignment.Right;digits.VerticalAlignment=VerticalAlignment.Center;digits.Margin=new(0,0,32,0);var raw=decoration["fan"].Str("color").TrimStart('#');if(uint.TryParse(raw,System.Globalization.NumberStyles.HexNumber,null,out var color))digits.Foreground=new SolidColorBrush(Windows.UI.Color.FromArgb(255,(byte)(color>>16),(byte)(color>>8),(byte)color));decoratedHeader.Children.Add(digits);}member.Margin=new(0,0,80,0);decoratedHeader.Children.Add(member);member=decoratedHeader;
        }
        header.Children.Add(member);var more=Action("\uE5D4","更多",()=>Request("more"));more.Width=32;more.MinWidth=32;more.MinHeight=32;more.Height=32;Grid.SetColumn(more,2);header.Children.Add(more);return header;
    }
}
