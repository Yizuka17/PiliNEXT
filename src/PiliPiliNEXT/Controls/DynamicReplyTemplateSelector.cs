using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using PiliPiliNEXT.Core;
namespace PiliPiliNEXT.Controls;
public sealed class DynamicReplyTemplateSelector:DataTemplateSelector
{
    public DataTemplate? Comment{get;set;}
    public DataTemplate? Reaction{get;set;}
    protected override DataTemplate SelectTemplateCore(object item)=>item is PiliPiliNEXT.Core.ReplyEntry or PiliPiliNEXT.Core.Comment?Comment!:Reaction!;
    protected override DataTemplate SelectTemplateCore(object item,DependencyObject container)=>SelectTemplateCore(item);
}
