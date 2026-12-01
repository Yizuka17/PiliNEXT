using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using PiliPiliNEXT.Core;

namespace PiliPiliNEXT.Controls;

public sealed record ImageSelection(IReadOnlyList<ReplyPicture> Pictures,int Index);
public sealed class SourceImageGridView:UserControl
{
    private readonly Canvas _canvas=new(){MaxWidth=525,HorizontalAlignment=HorizontalAlignment.Stretch};
    public event EventHandler<ImageSelection>? ImageRequested;
    public SourceImageGridView(IReadOnlyList<ReplyPicture> pictures)
    {
        HorizontalContentAlignment=HorizontalAlignment.Stretch;Content=_canvas;var buttons=new List<Button>();
        foreach(var (picture,index) in pictures.Select((x,i)=>(x,i)))
        {
            var button=new Button{Content=new ViewportImage{Url=picture.Url,DecodeWidth=480},Padding=new(0),BorderThickness=new(0),Background=null,CornerRadius=new(6),HorizontalContentAlignment=HorizontalAlignment.Stretch,VerticalContentAlignment=VerticalAlignment.Stretch};var selected=index;button.Click+=(_,_)=>ImageRequested?.Invoke(this,new(pictures,selected));_canvas.Children.Add(button);buttons.Add(button);
        }
        void Layout(double width)
        {
            if(width<=0||pictures.Count==0)return;width=Math.Min(525,width);var cell=(width-10)/3;var height=cell;if(pictures.Count==2)cell=height=(width-5)/2;
            if(pictures.Count==1){var w=Math.Max(1,pictures[0].Width);var h=Math.Max(1,pictures[0].Height);cell=w/h>1.45?width:w/h>=1||h/w<1.5?cell*2:cell*1.5;if(w!=1)cell=Math.Min(cell,w);height=cell*Math.Min(h/w,2.6);}
            var columns=pictures.Count==4?2:3;for(var i=0;i<buttons.Count;i++){buttons[i].Width=cell;buttons[i].Height=height;Canvas.SetLeft(buttons[i],i%columns*(cell+5));Canvas.SetTop(buttons[i],i/columns*(height+5));}_canvas.Height=Math.Ceiling(pictures.Count/(double)columns)*(height+5)-5;
        }
        _canvas.SizeChanged+=(_,args)=>Layout(args.NewSize.Width);
    }
}
