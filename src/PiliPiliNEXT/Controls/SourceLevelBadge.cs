using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Markup;

namespace PiliPiliNEXT.Controls;

// common/widgets/svg/level_icon.dart::LevelCanvas: exact canvas dimensions,
// LED segment masks/corner joining and original Material bolt glyph.
public sealed class SourceLevelBadge:UserControl
{
    public static readonly DependencyProperty LevelProperty=DependencyProperty.Register(nameof(Level),typeof(int),typeof(SourceLevelBadge),new PropertyMetadata(0,(s,_)=>((SourceLevelBadge)s).Render()));
    public static readonly DependencyProperty SeniorProperty=DependencyProperty.Register(nameof(Senior),typeof(bool),typeof(SourceLevelBadge),new PropertyMetadata(false,(s,_)=>((SourceLevelBadge)s).Render()));
    public int Level{get=>(int)GetValue(LevelProperty);set=>SetValue(LevelProperty,value);}
    public bool Senior{get=>(bool)GetValue(SeniorProperty);set=>SetValue(SeniorProperty,value);}
    private readonly Viewbox _view=new(){Stretch=Stretch.Uniform};
    public SourceLevelBadge(){Content=_view;Height=11;RegisterPropertyChangedCallback(HeightProperty,(_,_)=>Render());Render();}
    private void Render()
    {
        var right=Senior?1250d:930d;var canvas=new Canvas{Width=right,Height=466};_view.Child=canvas;Width=right*(double.IsFinite(Height)?Height:11)/466;
        var color=Level switch{0 or 1=>0xC0C0C0,2=>0x8BD29B,3=>0x7BCDEF,4=>0xFEBB8B,5=>0xEE672A,_=>0xF04C49};var background=new SolidColorBrush(Windows.UI.Color.FromArgb(255,(byte)(color>>16),(byte)(color>>8),(byte)color));var white=new SolidColorBrush(Microsoft.UI.Colors.White);
        void Rect(double l,double t,double r,double b,double tl=0,double tr=0,double bl=0,double br=0,Brush? fill=null){var element=new Border{Width=r-l,Height=b-t,CornerRadius=new(tl,tr,br,bl),Background=fill??white};Canvas.SetLeft(element,l);Canvas.SetTop(element,t);canvas.Children.Add(element);}
        Rect(0,48,right,466,27,0,27,27,background);Rect(576,0,right,49,27,27,fill:background);
        if(Senior){var bolt=new FontIcon{Glyph="\uF5CA",FontFamily=(FontFamily)Application.Current.Resources["PiliMaterialIcons"],FontSize=460,Foreground=white};Canvas.SetLeft(bolt,840);Canvas.SetTop(bolt,5);canvas.Children.Add(bolt);}
        Rect(56,106,123,415,20,20,20);Rect(122,347,256,415,0,20,0,20);Rect(296,106,363,283,20,20);Rect(476,106,543,283,20,20);
        canvas.Children.Add((Microsoft.UI.Xaml.Shapes.Path)XamlReader.Load("<Path xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' Fill='White' Data='M296,282 L296,292 A50,50 0 0 0 300,313 L395,408 A50,50 0 0 0 444,408 L539,313 A50,50 0 0 0 543,292 L543,282 L476,282 L419.5,340 L363,282 Z'/ >".Replace("/ >","/>")));
        if(Level==1){Rect(673,347,833,415,20,20,20,20);Rect(673,55,787,123,20,20,20);Rect(719,123,787,347);}
        else
        {
            var mask=Level switch{0=>0x7e,2=>0x6d,3=>0x79,4=>0x33,5=>0x5b,6=>0x5f,7=>0x70,8=>0x7f,9=>0x7b,_=>0x4f};var a=(mask&0x40)!=0;var b=(mask&0x20)!=0;var c=(mask&0x10)!=0;var d=(mask&8)!=0;var e=(mask&4)!=0;var f=(mask&2)!=0;var g=(mask&1)!=0;
            if(a)Rect(629,55,877,123,20,20,f?0:20,b?0:20);if(g)Rect(629,201,877,269,f?0:20,b?0:20,e?0:20,c?0:20);if(d)Rect(629,347,877,415,e?0:20,c?0:20,20,20);
            if(f)Rect(629,(a?123:55)-1,697,(g?201:e?235:269)+1,a?0:20,a?0:20,g||e?0:20,g||e?0:20);if(b)Rect(809,(a?123:55)-1,877,(g?201:c?235:269)+1,a?0:20,a?0:20,g||c?0:20,g||c?0:20);
            if(e)Rect(629,(g?269:f?235:201)-1,697,(d?347:415)+1,g||f?0:20,g||f?0:20,d?0:20,d?0:20);if(c)Rect(809,(g?269:b?235:201)-1,877,(d?347:415)+1,g||b?0:20,g||b?0:20,d?0:20,d?0:20);
        }
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(this,(Senior?"硬核":"")+Level+"级");
    }
}
