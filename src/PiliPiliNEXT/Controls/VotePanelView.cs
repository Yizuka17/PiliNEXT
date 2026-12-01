using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using PiliPiliNEXT.Core;
using PiliPiliNEXT.Services;

namespace PiliPiliNEXT.Controls;

// dynamics/widgets/vote.dart::VotePanel,PercentageChip: retain the original title,
// description/end date, option area, ratio/anonymous checkboxes and submit order.
public sealed class VotePanelView:ContentControl
{
    private readonly VoteController _controller;
    private readonly CancellationToken _ct;
    private bool _percentage,_anonymous;
    private readonly StackPanel _intro=new(){Spacing=8},_right=new(){Spacing=8};
    private readonly Grid _layout=new(){ColumnSpacing=12};
    private List<FolloweeVote> _followees=[];
    public event EventHandler<string>? ImageRequested;
    public event EventHandler<List<FolloweeVote>>? FolloweesRequested;
    public event EventHandler<Exception>? Failed;
    public VoteController Controller=>_controller;
    public VotePanelView(VoteController controller,CancellationToken ct)
    {
        _controller=controller;_ct=ct;_percentage=!controller.Enabled;
        HorizontalContentAlignment=HorizontalAlignment.Stretch;MinWidth=280;MaxWidth=625;
        _layout.ColumnDefinitions.Add(new(){Width=new(1,GridUnitType.Star)});_layout.ColumnDefinitions.Add(new(){Width=new(1,GridUnitType.Star)});
        _layout.Children.Add(_intro);_layout.Children.Add(_right);Content=_layout;
        SizeChanged+=(_,_)=>Layout();Render();
    }
    private static TextBlock Label(string value,double size=14)=>new(){Text=value,FontSize=size,TextWrapping=TextWrapping.Wrap};
    public void SetFollowees(List<FolloweeVote> value){_followees=value;Render();}
    public void SelectChoice(int id){_controller.Select(id,!_controller.Selected.Contains(id));Render();}
    private void Layout()
    {
        var root=XamlRoot?.Size??new Windows.Foundation.Size(800,800);var portrait=root.Width<600||Math.Min(root.Width,root.Height)>=600;
        if(portrait){_layout.RowDefinitions.Clear();_layout.RowDefinitions.Add(new(){Height=GridLength.Auto});_layout.RowDefinitions.Add(new(){Height=GridLength.Auto});Grid.SetColumn(_right,0);Grid.SetRow(_right,1);Grid.SetColumnSpan(_intro,2);Grid.SetColumnSpan(_right,2);_right.Margin=new(0,12,0,0);}
        else{Grid.SetRow(_right,0);Grid.SetColumn(_right,1);Grid.SetColumnSpan(_intro,1);Grid.SetColumnSpan(_right,1);_right.Margin=new(0);}
    }
    private void Render()
    {
        _intro.Children.Clear();_right.Children.Clear();var vote=_controller.Vote;var enabled=_controller.Enabled;
        var title=new Grid{ColumnSpacing=3};title.ColumnDefinitions.Add(new(){Width=new(1,GridUnitType.Star)});title.ColumnDefinitions.Add(new(){Width=GridLength.Auto});var heading=Label(vote.Title,16);heading.FontWeight=Microsoft.UI.Text.FontWeights.SemiBold;title.Children.Add(heading);
        if(_followees.Count>0){var faces=new StackPanel{Orientation=Orientation.Horizontal,Spacing=-8};foreach(var person in _followees.Take(3))faces.Children.Add(new Border{Width=28,Height=28,CornerRadius=new(14),Child=new ViewportImage{Url=person.Face,DecodeWidth=56}});faces.Children.Add(new FontIcon{Glyph="\uE76C",FontSize=14,Margin=new(12,0,0,0)});var show=new Button{Content=faces,Background=null,BorderThickness=new(0),Padding=new(0)};Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(show,"关注的人的投票");show.Click+=(_,_)=>FolloweesRequested?.Invoke(this,_followees);Grid.SetColumn(show,1);title.Children.Add(show);}
        _intro.Children.Add(title);if(vote.Description.Length>0){var description=Label(vote.Description);ThemeBinding.Foreground(description,"PiliMutedBrush");_intro.Children.Add(description);}
        _intro.Children.Add(Label("至 "+DateTimeOffset.FromUnixTimeSeconds(vote.EndsAt).LocalDateTime.ToString("yyyy-MM-dd HH:mm:ss"),13));var count=Label(Json.Count(vote.Participants)+"人参与",13);ThemeBinding.Foreground(count,"AccentTextFillColorPrimaryBrush");_intro.Children.Add(count);
        var optionHeading=new Grid();optionHeading.Children.Add(Label(enabled?"投票选项":_controller.Selected.Count==0?"已结束":"已完成"));if(enabled)optionHeading.Children.Add(new TextBlock{Text=$"{_controller.Selected.Count} / {vote.MaximumChoices}",HorizontalAlignment=HorizontalAlignment.Right});_right.Children.Add(optionHeading);
        var options=new StackPanel{Spacing=8};var total=vote.Choices.Sum(x=>(double)x.Count);
        if(vote.Type==1)
        {
            var pictureGrid=new Grid{ColumnSpacing=10,RowSpacing=10};
            void PictureColumns(double width){var columns=Math.Max(1,(int)Math.Ceiling(width/110));pictureGrid.ColumnDefinitions.Clear();pictureGrid.RowDefinitions.Clear();for(var i=0;i<columns;i++)pictureGrid.ColumnDefinitions.Add(new(){Width=new(1,GridUnitType.Star)});for(var i=0;i<pictureGrid.Children.Count;i++){if(i%columns==0)pictureGrid.RowDefinitions.Add(new(){Height=GridLength.Auto});Grid.SetColumn((FrameworkElement)pictureGrid.Children[i],i%columns);Grid.SetRow((FrameworkElement)pictureGrid.Children[i],i/columns);}}
            foreach(var choice in vote.Choices)
            {
                var selected=_controller.Selected.Contains(choice.Id);var item=new StackPanel{Spacing=5};var cover=new Grid();var image=new ViewportImage{Url=choice.Image,DecodeWidth=240};cover.Children.Add(image);cover.SizeChanged+=(_,e)=>image.Height=e.NewSize.Width;
                if(enabled||selected){var check=new Border{Width=20,Height=20,CornerRadius=new(10),BorderThickness=new(1),HorizontalAlignment=HorizontalAlignment.Right,VerticalAlignment=VerticalAlignment.Top,Margin=new(4),Child=selected?new FontIcon{Glyph="\uE73E",FontSize=12}:null};ThemeBinding.BorderBrush(check,"AccentFillColorDefaultBrush");if(selected)ThemeBinding.Background(check,"PiliSelectedBrush");cover.Children.Add(check);}
                if(_percentage){var fraction=total==0?0:choice.Count/total;var progress=new ProgressBar{Minimum=0,Maximum=1,Value=fraction,Height=3,VerticalAlignment=VerticalAlignment.Bottom};cover.Children.Add(progress);var badge=new Border{CornerRadius=new(3),Padding=new(3,1,3,1),HorizontalAlignment=HorizontalAlignment.Right,VerticalAlignment=VerticalAlignment.Bottom,Margin=new(6,0,6,8),Child=Label(fraction.ToString("P0"),12)};ThemeBinding.Background(badge,"PiliSelectedBrush");cover.Children.Add(badge);}
                item.Children.Add(cover);var text=Label(choice.Description,13);text.MaxLines=2;text.TextTrimming=TextTrimming.CharacterEllipsis;text.Height=45;text.Margin=new(5,0,5,0);item.Children.Add(text);var button=new Button{Content=item,Padding=new(0),CornerRadius=new(6),BorderThickness=new(0),HorizontalContentAlignment=HorizontalAlignment.Stretch,VerticalContentAlignment=VerticalAlignment.Stretch,HorizontalAlignment=HorizontalAlignment.Stretch};button.Click+=(_,_)=>{if(enabled&&!_controller.Busy)SelectChoice(choice.Id);};button.RightTapped+=(_,e)=>{ImageRequested?.Invoke(this,choice.Image);e.Handled=true;};button.Holding+=(_,e)=>{if(e.HoldingState==Microsoft.UI.Input.HoldingState.Started){ImageRequested?.Invoke(this,choice.Image);e.Handled=true;}};pictureGrid.Children.Add(button);
            }
            pictureGrid.SizeChanged+=(_,e)=>PictureColumns(e.NewSize.Width);PictureColumns(280);options.Children.Add(pictureGrid);
        }
        else foreach(var choice in vote.Choices)
        {
            var selected=_controller.Selected.Contains(choice.Id);var row=new Grid{Padding=new(12,8,12,8),ColumnSpacing=8};row.ColumnDefinitions.Add(new(){Width=new(1,GridUnitType.Star)});row.ColumnDefinitions.Add(new(){Width=GridLength.Auto});var text=Label(choice.Description+(selected?"  ✓":""));text.MaxLines=1;text.TextTrimming=TextTrimming.CharacterEllipsis;row.Children.Add(text);
            var fraction=total==0?0:choice.Count/total;if(_percentage){var percent=Label(fraction.ToString("P0"));Grid.SetColumn(percent,1);row.Children.Add(percent);}
            var grid=new Grid();if(_percentage){var fill=new Border{HorizontalAlignment=HorizontalAlignment.Left,Opacity=.25};ThemeBinding.Background(fill,selected?"AccentFillColorDefaultBrush":"PiliMutedBrush");grid.Children.Add(fill);grid.SizeChanged+=(_,e)=>fill.Width=e.NewSize.Width*fraction;}grid.Children.Add(row);var button=new Button{Content=grid,Padding=new(0),CornerRadius=new(8),HorizontalAlignment=HorizontalAlignment.Stretch,HorizontalContentAlignment=HorizontalAlignment.Stretch};if(selected)ThemeBinding.Background(button,"PiliSelectedBrush");button.Click+=(_,_)=>{if(enabled&&!_controller.Busy)SelectChoice(choice.Id);};options.Children.Add(button);
        }
        _right.Children.Add(options);
        if(enabled)
        {
            var checks=new StackPanel{Orientation=Orientation.Horizontal,Spacing=16};var percentage=new CheckBox{Content="显示比例",IsChecked=_percentage};percentage.Click+=(_,_)=>{_percentage=percentage.IsChecked==true;Render();};var anonymous=new CheckBox{Content="匿名",IsChecked=_anonymous};anonymous.Click+=(_,_)=>_anonymous=anonymous.IsChecked==true;checks.Children.Add(percentage);checks.Children.Add(anonymous);_right.Children.Add(checks);
            var submit=new Button{Content="投票",HorizontalAlignment=HorizontalAlignment.Stretch,HorizontalContentAlignment=HorizontalAlignment.Center,IsEnabled=_controller.Selected.Count>0&&!_controller.Busy,MinHeight=40};submit.Click+=async(_,_)=>{IsHitTestVisible=false;submit.IsEnabled=false;try{await _controller.SubmitAsync(_anonymous,_ct);_ct.ThrowIfCancellationRequested();_percentage=true;}catch(OperationCanceledException){}catch(Exception ex){Failed?.Invoke(this,ex);}finally{IsHitTestVisible=true;if(!_ct.IsCancellationRequested)Render();}};_right.Children.Add(submit);
        }
        Layout();
    }
}
