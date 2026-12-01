using System.Collections.ObjectModel;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using PiliPiliNEXT.Core;

namespace PiliPiliNEXT;

public sealed partial class MainWindow
{
    private sealed class PgcIndexState
    {
        internal List<PgcCondition>? Conditions;
        internal readonly Dictionary<string,string> Filters=[];
        internal readonly ObservableCollection<PgcCard> Cards=[];
        internal bool Expanded,HasMore=true;
        internal int Page=1;
        internal double Offset;
    }
    // pages/pgc_index/controller.dart and view.dart: server conditions, default first values,
    // per-cinema-tab filter state, expanded rows, refresh and has_next pagination.
    private async Task ShowPgcIndexPageAsync(bool cinema)
    {
        BeginSourceRoute(cinema?"影视索引":"番剧索引");PageTitle.Text="索引";var ct=_pageLoad.Token;
        var states=new Dictionary<int,PgcIndexState>();var indexType=cinema?(int?)102:null;PgcIndexState? active=null;CancellationTokenSource? request=null;var loading=false;
        var root=new Grid();root.RowDefinitions.Add(new(){Height=GridLength.Auto});root.RowDefinitions.Add(new(){Height=new(1,GridUnitType.Star)});
        var categories=new StackPanel{Orientation=Orientation.Horizontal};root.Children.Add(categories);var grid=PgcGrid();var pull=new RefreshContainer{Content=grid};Grid.SetRow(pull,1);root.Children.Add(pull);ScrollViewer? scroll=null;
        void Error(Exception ex)
        {var panel=new StackPanel{Spacing=12,Padding=new(16)};panel.Children.Add(Text(Friendly(ex)));var retry=new Button{Content="重试"};retry.Click+=async(_,_)=>await Load(indexType);panel.Children.Add(retry);grid.Header=panel;}
        void Filters(PgcIndexState state)
        {
            var panel=new StackPanel{Padding=new(0,cinema?12:0,0,12)};var conditions=state.Conditions!;var count=conditions.Count>5&&!state.Expanded?conditions.Count/2:conditions.Count;
            for(var i=0;i<count;i++)
            {
                var condition=conditions[i];var row=new StackPanel{Orientation=Orientation.Horizontal,Spacing=12,Margin=new(12,i==0?0:10,12,0)};
                foreach(var option in condition.Options){var value=option.Value;var button=new ToggleButton{Content=option.Label,IsChecked=state.Filters.GetValueOrDefault(condition.Key)==value,MinHeight=28,Height=28,Style=(Style)Application.Current.Resources["PiliPillTab"]};button.Click+=async(_,_)=>{state.Filters[condition.Key]=value;await Load(indexType,true);};row.Children.Add(button);}
                panel.Children.Add(new ScrollViewer{Content=row,HorizontalScrollMode=ScrollMode.Enabled,VerticalScrollMode=ScrollMode.Disabled,HorizontalScrollBarVisibility=ScrollBarVisibility.Hidden});
            }
            if(conditions.Count>5){var expand=new Button{Content=state.Expanded?"收起 ⌃":"展开 ⌄",HorizontalAlignment=HorizontalAlignment.Center,Background=null,BorderThickness=new(0),Margin=new(0,8,0,0)};expand.Click+=(_,_)=>{state.Expanded=!state.Expanded;Filters(state);};panel.Children.Add(expand);}grid.Header=panel;
        }
        async Task More()
        {
            if(loading||active is null||!active.HasMore||request is null)return;var state=active;var type=indexType;var token=request.Token;loading=true;
            try{var data=await _api.PgcIndexAsync(type,state.Page,state.Filters,token);token.ThrowIfCancellationRequested();if(!ReferenceEquals(active,state))return;foreach(var card in data.Cards)if(!state.Cards.Any(x=>x.SeasonId==card.SeasonId))state.Cards.Add(card);state.Page++;state.HasMore=data.HasMore;}
            catch(OperationCanceledException){}catch(Exception ex){if(!token.IsCancellationRequested)Report(ex);}finally{if(!token.IsCancellationRequested)loading=false;}
        }
        async Task Load(int? type,bool reset=false)
        {
            request?.Cancel();request?.Dispose();request=CancellationTokenSource.CreateLinkedTokenSource(ct);var token=request.Token;loading=false;indexType=type;
            var key=type??-1;if(!states.TryGetValue(key,out var state)){state=new();states[key]=state;}active=state;if(reset){state.Cards.Clear();state.Page=1;state.HasMore=true;state.Offset=0;}grid.ItemsSource=state.Cards;grid.Header=null;Busy.IsActive=true;
            try
            {
                if(state.Conditions is null){var conditions=await _api.PgcConditionsAsync(type,token);token.ThrowIfCancellationRequested();state.Conditions=conditions;foreach(var condition in state.Conditions)if(condition.Options.FirstOrDefault() is {} first)state.Filters[condition.Key]=first.Value;}
                Filters(state);if(state.Cards.Count==0&&state.HasMore)await More();token.ThrowIfCancellationRequested();scroll?.ChangeView(null,state.Offset,null,true);
            }
            catch(OperationCanceledException){}catch(Exception ex){if(!token.IsCancellationRequested)Error(ex);}finally{if(!token.IsCancellationRequested)Busy.IsActive=false;}
        }
        if(cinema)foreach(var (title,type) in new[]{("全部",102),("电影",2),("电视剧",5),("纪录片",3),("综艺",7)}){var value=type;var tab=new ToggleButton{Content=title,IsChecked=type==102,Style=(Style)Application.Current.Resources["PiliTab"]};tab.Click+=async(_,_)=>{foreach(var child in categories.Children.OfType<ToggleButton>())child.IsChecked=ReferenceEquals(child,tab);if(indexType==value)scroll?.ChangeView(null,0,null);else await Load(value);};categories.Children.Add(tab);}
        grid.ContainerContentChanging+=(sender,args)=>{if(!args.InRecycleQueue&&active is not null&&args.ItemIndex==active.Cards.Count-1)_=More();};grid.Loaded+=(_,_)=>{scroll=FindScroll(grid);if(scroll is not null)scroll.ViewChanged+=(_,_)=>{if(active is not null)active.Offset=scroll.VerticalOffset;};};
        pull.RefreshRequested+=async(_,args)=>{var deferral=args.GetDeferral();try{await Load(indexType,true);}finally{deferral.Complete();}};ShowPage(root);await Load(indexType);
    }
}
