using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using PiliPiliNEXT.Core;

namespace PiliPiliNEXT.Controls;
public sealed class ArticleTemplateSelector:DataTemplateSelector
{
    public DataTemplate? Paragraph{get;set;}
    public DataTemplate? Comment{get;set;}
    protected override DataTemplate SelectTemplateCore(object item)=>item is ArticleBlock?Paragraph!:Comment!;
    protected override DataTemplate SelectTemplateCore(object item,DependencyObject container)=>SelectTemplateCore(item);
}
