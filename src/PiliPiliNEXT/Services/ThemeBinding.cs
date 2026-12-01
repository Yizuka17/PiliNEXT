using System.Runtime.CompilerServices;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Markup;

namespace PiliPiliNEXT.Services;

// ResourceDictionary[key] in code uses the application theme, which can differ from
// the window's RequestedTheme. A ThemeResource setter resolves against the element
// and continues to update when the user switches appearance in the running window.
internal static class ThemeBinding
{
    private sealed class Original(Style? style){internal readonly Style? Style=style;internal readonly Dictionary<string,(DependencyProperty Property,string Key)> Bindings=[];}
    private static readonly ConditionalWeakTable<FrameworkElement,Original> Originals=new();
    private static readonly Dictionary<(string Type,string Bindings,Style? Base),Style> Styles=[];
    private static void Set(FrameworkElement element,string type,string property,DependencyProperty dependencyProperty,string key)
    {
        var original=Originals.GetValue(element,target=>new(target.Style));original.Bindings[property]=(dependencyProperty,key);
        var signature=string.Join('|',original.Bindings.OrderBy(x=>x.Key).Select(x=>x.Key+"="+x.Value.Key));var cache=(type,signature,original.Style);
        if(!Styles.TryGetValue(cache,out var style))
        {
            var setters=string.Concat(original.Bindings.Select(x=>"<Setter Property='"+x.Key+"' Value='{ThemeResource "+x.Value.Key+"}'/>"));style=(Style)XamlReader.Load("<Style xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' TargetType='"+type+"'>"+setters+"</Style>");
            if(original.Style is not null)style.BasedOn=original.Style;Styles[cache]=style;
        }
        foreach(var binding in original.Bindings.Values)element.ClearValue(binding.Property);element.Style=style;
    }
    internal static void Foreground(FrameworkElement element,string key)
    {
        if(element is TextBlock)Set(element,"TextBlock","Foreground",TextBlock.ForegroundProperty,key);
        else if(element is FontIcon)Set(element,"FontIcon","Foreground",IconElement.ForegroundProperty,key);
        else if(element is Control)Set(element,element is ToggleButton?"ToggleButton":element is Button?"Button":"Control","Foreground",Control.ForegroundProperty,key);
    }
    internal static void Background(FrameworkElement element,string key)
    {
        if(element is Border)Set(element,"Border","Background",Border.BackgroundProperty,key);
        else if(element is Grid)Set(element,"Grid","Background",Panel.BackgroundProperty,key);
        else if(element is StackPanel)Set(element,"StackPanel","Background",Panel.BackgroundProperty,key);
        else if(element is Control)Set(element,element is ToggleButton?"ToggleButton":element is Button?"Button":"Control","Background",Control.BackgroundProperty,key);
    }
    internal static void BorderBrush(Border element,string key)=>Set(element,"Border","BorderBrush",Border.BorderBrushProperty,key);
}
