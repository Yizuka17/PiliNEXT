using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using PiliPiliNEXT.Core;

namespace PiliPiliNEXT;

public sealed partial class MainWindow
{
    private bool _favoriteHoldConsumed,_favoriteDialogOpen;
    private async Task ChooseQuickFavoriteAsync()
    {
        var ct=_pageLoad.Token;
        try
        {
            var data=await _api.FavoriteFoldersAsync(ct);ct.ThrowIfCancellationRequested();
            var choices=new ComboBox{HorizontalAlignment=HorizontalAlignment.Stretch};
            foreach(var row in data["list"].Items())choices.Items.Add(new ComboBoxItem{Content=row.Str("title"),Tag=row.Long("id")});
            choices.SelectedItem=choices.Items.OfType<ComboBoxItem>().FirstOrDefault(x=>(long)x.Tag==_store.Backup.Settings.Long("quickFavId"));if(choices.SelectedIndex<0&&choices.Items.Count>0)choices.SelectedIndex=0;
            var dialog=new ContentDialog{XamlRoot=Root.XamlRoot,Title="选择默认收藏夹",Content=choices,PrimaryButtonText="保存",CloseButtonText="取消",IsPrimaryButtonEnabled=choices.Items.Count>0};
            if(await dialog.ShowAsync()==ContentDialogResult.Primary&&choices.SelectedItem is ComboBoxItem{Tag:long id}&&!ct.IsCancellationRequested){_store.Backup.Settings["quickFavId"]=id;_store.Save();Tip("默认收藏夹已保存");}
        }
        catch(OperationCanceledException){}catch(Exception ex){Report(ex);}
    }
    private void InitializeFavoriteHold()
    {
        FavoriteButton.PointerPressed+=(_,_)=>_favoriteHoldConsumed=false;
        FavoriteButton.Holding+=async(_,e)=>{if(e.HoldingState!=Microsoft.UI.Input.HoldingState.Started||!_store.Backup.Bool("enableQuickFav"))return;_favoriteHoldConsumed=true;e.Handled=true;await ShowFavoriteFoldersForVideoAsync();};
        FavoriteButton.RightTapped+=async(_,e)=>{if(!_store.Backup.Bool("enableQuickFav"))return;e.Handled=true;await ShowFavoriteFoldersForVideoAsync();};
    }
    private async Task AddVideoToFolderAsync(VideoDetails details,long id,CancellationToken ct)
    {
        await _api.PostAsync("/x/v3/fav/resource/deal",new(){["rid"]=details.Card.Aid.ToString(),["type"]="2",["add_media_ids"]=id.ToString()},ct:ct);
        if(ct.IsCancellationRequested||!ReferenceEquals(details,_details))return;
        if(!_favorited){_favorited=true;_favoriteCount++;}UpdateVideoActions();
    }
}
