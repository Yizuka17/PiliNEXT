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
            foreach(var term in SearchHistory().Take(20))
            {
                var row=new Grid{ColumnSpacing=4};row.ColumnDefinitions.Add(new(){Width=new(1,GridUnitType.Star)});row.ColumnDefinitions.Add(new(){Width=GridLength.Auto});
                var open=AsyncButton(term,()=>SubmitSearchAsync(term));open.HorizontalAlignment=HorizontalAlignment.Stretch;row.Children.Add(open);var remove=ActionButton("移除",()=>{SaveSearchHistory(SearchHistory().Where(x=>x!=term));Render();});Grid.SetColumn(remove,1);row.Children.Add(remove);history.Children.Add(row);
            }
        }
        Render();
    }
    private async Task PopulateSearchDiscoveryAsync(StackPanel host,CancellationToken ct)
    {
        try{var words=await _api.SearchDiscoveryAsync(ct);ct.ThrowIfCancellationRequested();foreach(var word in words)host.Children.Add(AsyncButton(word,()=>SubmitSearchAsync(word)));}
        catch(OperationCanceledException){}catch(Exception){if(!ct.IsCancellationRequested)host.Children.Add(Text("搜索发现暂时无法加载",12));}
    }
    private async Task PopulateDefaultSearchAsync(CancellationToken ct)
    {
        try{var term=await _api.SearchDefaultAsync(ct);ct.ThrowIfCancellationRequested();if(_section=="搜索"&&!IsLibrarySearch){_defaultSearchTerm=term;SearchBox.PlaceholderText=term.Length>0?term:"搜索视频或粘贴 BV 号";}}
        catch(OperationCanceledException){}catch(Exception){}
    }
}
