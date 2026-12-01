using System.Text.Json.Nodes;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using PiliPiliNEXT.Core;

namespace PiliPiliNEXT;

public sealed partial class MainWindow
{
    private CancellationTokenSource? _suggestionLoad;
    private string _defaultSearchTerm="";
    private string[] SearchHistory()=>_store.ReadPrivateList("search-history").Items().Select(x=>x.ToString()).ToArray();
    private void SaveSearchHistory(IEnumerable<string> values)=>_store.SavePrivateList("search-history",new JsonArray(values.Select(x=>(JsonNode?)JsonValue.Create(x)).ToArray()));
    private void RememberSearch(string word)
    {
        if(!_store.Bool("incognito")&&_store.Backup.Bool("recordSearchHistory",true))SaveSearchHistory(SearchPreferences.AddHistory(SearchHistory(),word));
    }
    private async Task SubmitSearchAsync(string text)
    {
        if(text.Length==0)text=_defaultSearchTerm;
        if(text.Length==0)return;
        _suggestionLoad?.Cancel();SearchBox.ItemsSource=null;
        var bv=System.Text.RegularExpressions.Regex.Match(text,"BV[0-9A-Za-z]{10}");
        if(bv.Success){await OpenVideoAsync(new(bv.Value,0,"","","",0,"",""));return;}
        RememberSearch(text);SearchBox.Text=text;_keyword=text;await NavigateAsync("搜索");
    }
    private async void Search_TextChanged(AutoSuggestBox sender,AutoSuggestBoxTextChangedEventArgs e)
    {
        _suggestionLoad?.Cancel();
        if(e.Reason!=AutoSuggestionBoxTextChangeReason.UserInput||_section!="搜索"||IsLibrarySearch||!_store.Backup.Bool("searchSuggestion",true)){sender.ItemsSource=null;return;}
        var term=sender.Text.Trim();if(term.Length==0){sender.ItemsSource=null;return;}
        var request=CancellationTokenSource.CreateLinkedTokenSource(_pageLoad.Token);_suggestionLoad=request;
        try{await Task.Delay(300,request.Token);var suggestions=await _api.SearchSuggestionsAsync(term,request.Token);if(!request.IsCancellationRequested&&ReferenceEquals(request,_suggestionLoad)&&sender.Text.Trim()==term)sender.ItemsSource=suggestions;}
        catch(OperationCanceledException){}catch(Exception){if(ReferenceEquals(request,_suggestionLoad))sender.ItemsSource=null;}
        finally{if(ReferenceEquals(request,_suggestionLoad))_suggestionLoad=null;request.Dispose();}
    }
    private void Search_SuggestionChosen(AutoSuggestBox sender,AutoSuggestBoxSuggestionChosenEventArgs e){if(e.SelectedItem is string term)sender.Text=term;}
    private void BuildSearchHistory(StackPanel stack)
    {
        if(_store.Bool("incognito"))return;
        var history=new StackPanel{Spacing=8};stack.Children.Add(history);
        void Render()
        {
            history.Children.Clear();var bar=new Grid();bar.ColumnDefinitions.Add(new(){Width=new(1,GridUnitType.Star)});bar.ColumnDefinitions.Add(new(){Width=GridLength.Auto});bar.Children.Add(Text("搜索历史",18));
            var clear=AsyncButton("清空",async()=>{if(await ConfirmLibraryAsync("清空搜索历史","确定清空本机搜索历史？")){SaveSearchHistory([]);Render();}});Grid.SetColumn(clear,1);bar.Children.Add(clear);history.Children.Add(bar);
            var chips=new Grid{ColumnSpacing=6,RowSpacing=6};history.Children.Add(chips);
            var terms=SearchHistory().Take(24).ToArray();var columns=2;
            for(var col=0;col<columns;col++)chips.ColumnDefinitions.Add(new(){Width=new(1,GridUnitType.Star)});
            for(var i=0;i<terms.Length;i++)
            {
                var term=terms[i];while(chips.RowDefinitions.Count<=i/columns)chips.RowDefinitions.Add(new(){Height=GridLength.Auto});
                var open=AsyncButton(term,()=>SubmitSearchAsync(term));open.HorizontalAlignment=HorizontalAlignment.Stretch;open.Content=new TextBlock{Text=term,MaxLines=1,TextTrimming=TextTrimming.CharacterEllipsis};
                var menu=new MenuFlyout();var remove=new MenuFlyoutItem{Text="移除记录"};remove.Click+=(_,_)=>{SaveSearchHistory(SearchHistory().Where(x=>x!=term));Render();};menu.Items.Add(remove);open.ContextFlyout=menu;
                Grid.SetRow(open,i/columns);Grid.SetColumn(open,i%columns);chips.Children.Add(open);
            }
            if(terms.Length==0)history.Children.Add(Text("暂无搜索记录",12));
        }
        Render();
    }
    private void AddSearchWord(Grid grid,string word,Func<Task> action)
    {
        if(grid.ColumnDefinitions.Count==0){grid.ColumnDefinitions.Add(new(){Width=new(1,GridUnitType.Star)});grid.ColumnDefinitions.Add(new(){Width=new(1,GridUnitType.Star)});}
        var index=grid.Children.Count;while(grid.RowDefinitions.Count<=index/2)grid.RowDefinitions.Add(new(){Height=GridLength.Auto});
        var button=AsyncButton(word,action);button.Style=(Style)Application.Current.Resources["PiliIconButton"];button.HorizontalAlignment=HorizontalAlignment.Stretch;button.HorizontalContentAlignment=HorizontalAlignment.Left;button.Padding=new Thickness(4);button.Content= new TextBlock{Text=word,TextTrimming=TextTrimming.CharacterEllipsis,MaxLines=1,FontSize=14};Grid.SetRow(button,index/2);Grid.SetColumn(button,index%2);grid.Children.Add(button);
    }
    private async Task PopulateSearchDiscoveryAsync(Grid host,CancellationToken ct)
    {
        try{var words=await _api.SearchDiscoveryAsync(ct);ct.ThrowIfCancellationRequested();foreach(var word in words)AddSearchWord(host,word,()=>SubmitSearchAsync(word));}
        catch(OperationCanceledException){}catch(Exception){if(!ct.IsCancellationRequested)AddSearchWord(host,"搜索发现暂时无法加载",()=>Task.CompletedTask);}
    }
    private async Task PopulateDefaultSearchAsync(CancellationToken ct)
    {
        try{var term=await _api.SearchDefaultAsync(ct);ct.ThrowIfCancellationRequested();if(_section=="搜索"&&!IsLibrarySearch){_defaultSearchTerm=term;SearchBox.PlaceholderText=term.Length>0?term:"搜索视频或粘贴 BV 号";}}
        catch(OperationCanceledException){}catch(Exception){}
    }
}
