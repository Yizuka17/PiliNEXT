using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using PiliPiliNEXT.Core;

namespace PiliPiliNEXT.Controls;
public sealed class TopicTemplateSelector:DataTemplateSelector
{
    public DataTemplate? Card{get;set;}
    public DataTemplate? Fold{get;set;}
    protected override DataTemplate SelectTemplateCore(object item)=>item is DynamicEntry{Fold.Length:>0}?Fold!:Card!;
    protected override DataTemplate SelectTemplateCore(object item,DependencyObject container)=>SelectTemplateCore(item);
}
