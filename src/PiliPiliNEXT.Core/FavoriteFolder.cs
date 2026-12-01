using System.Net.Http.Headers;
using System.Text.Json.Nodes;

namespace PiliPiliNEXT.Core;

public sealed record FavoriteFolder(long Id,string Title,string Intro,string Cover,int Attr,long Owner=0,long MediaCount=0,int FavState=0)
{
    public bool IsDefault=>(Attr&2)==0;public bool IsPublic=>(Attr&1)==0;
    internal static FavoriteFolder From(JsonNode x)=>new(x.Long("id"),x.Str("title"),x.Str("intro"),Json.ImageUrl(x.Str("cover")),(int)x.Long("attr"),x["upper"].Long("mid"),x.Long("media_count"),(int)x.Long("fav_state"));
}

public sealed partial class BiliClient
{
    // http/fav.dart::favFolderInfo,addOrEditFolder,deleteFolder,sortFavFolder,cleanFav.
    public async Task<FavoriteFolder> FavoriteFolderAsync(long id,CancellationToken ct=default)
    {var x=await GetAsync("/x/v3/fav/folder/info",new(){["media_id"]=id.ToString()},ct:ct);return FavoriteFolder.From(x);}
    public Task<JsonNode> SaveFavoriteFolderAsync(FavoriteFolder folder,bool create,CancellationToken ct=default)
    {
        if(string.IsNullOrEmpty(folder.Title)||new System.Globalization.StringInfo(folder.Title).LengthInTextElements>20)throw new ArgumentException("名称不能为空且最多20个字。");
        if(new System.Globalization.StringInfo(folder.Intro).LengthInTextElements>200)throw new ArgumentException("简介最多200个字。");
        var fields=new Dictionary<string,string>{["title"]=folder.Title,["intro"]=folder.Intro,["privacy"]=folder.IsPublic?"0":"1",["cover"]=folder.Cover};if(!create)fields["media_id"]=folder.Id.ToString();
        return PostAsync(create?"/x/v3/fav/folder/add":"/x/v3/fav/folder/edit",fields,ct:ct);
    }
    public Task<JsonNode> DeleteFavoriteFolderAsync(long id,CancellationToken ct=default)=>PostAsync("/x/v3/fav/folder/del",new(){["media_ids"]=id.ToString(),["platform"]="web"},ct:ct);
    public Task<JsonNode> SortFavoriteFoldersAsync(IEnumerable<long> ids,CancellationToken ct=default)=>PostAsync("/x/v3/fav/folder/sort",new(){["sort"]=string.Join(',',ids)},ct:ct,appSign:true);
    public Task<JsonNode> SortFavoriteResourcesAsync(long folder,IEnumerable<string> moves,CancellationToken ct=default)=>PostAsync("/x/v3/fav/resource/sort",new(){["media_id"]=folder.ToString(),["sort"]=string.Join(',',moves)},ct:ct,appSign:true);
    public Task<JsonNode> CleanFavoriteAsync(long id,CancellationToken ct=default)=>PostAsync("/x/v3/fav/resource/clean",new(){["media_id"]=id.ToString(),["platform"]="web"},ct:ct);
    // http/msg.dart::uploadImage: native picker supplies only the image explicitly selected by the user.
    public async Task<string> UploadFavoriteCoverAsync(Stream image,string fileName,CancellationToken ct=default)
    {
        if(_backup.Mid()=="0")throw new InvalidOperationException("请先登录。");
        using var body=new MultipartFormDataContent();body.Add(new StringContent("medialist"),"bucket");body.Add(new StringContent("cover"),"dir");body.Add(new StringContent(_backup.Csrf()),"csrf");
        var file=new StreamContent(image);file.Headers.ContentType=new MediaTypeHeaderValue(Path.GetExtension(fileName).ToLowerInvariant() switch{".png"=>"image/png",".webp"=>"image/webp",_=>"image/jpeg"});body.Add(file,"file",Path.GetFileName(fileName));
        using var request=new HttpRequestMessage(HttpMethod.Post,"https://api.bilibili.com/x/upload/web/image"){Content=body};AddCookie(request,0);
        using var response=await _http.SendAsync(request,ct);response.EnsureSuccessStatusCode();var root=JsonNode.Parse(await response.Content.ReadAsStringAsync(ct))!;
        if(root.Long("code")!=0)throw new BiliApiException((int)root.Long("code"),root.Str("message","上传失败"));return root["data"].Str("location");
    }
}

// fav_folder_sort/view.dart::onReorderItem and fav_sort/view.dart::onReorderItem.
public sealed class FavoriteOrderDraft
{
    public System.Collections.ObjectModel.ObservableCollection<LibraryEntry> Items{get;}
    public List<string> Moves{get;}=[];
    public bool Dirty{get;private set;}
    public event Action? DefaultMoveRejected;
    private bool _restoring;
    public FavoriteOrderDraft(IEnumerable<LibraryEntry> items,bool folders)
    {
        Items=new(items);Items.CollectionChanged+=(_,e)=>
        {
            if(_restoring||e.Action!=System.Collections.Specialized.NotifyCollectionChangedAction.Move)return;
            if(folders&&(e.OldStartingIndex==0||e.NewStartingIndex==0))
            {_restoring=true;try{Items.Move(e.NewStartingIndex,e.OldStartingIndex);}finally{_restoring=false;}DefaultMoveRejected?.Invoke();return;}
            Dirty=true;if(!folders)Moves.Add($"{(e.NewStartingIndex==0?"0:0":Items[e.NewStartingIndex-1].Key)}:{Items[e.NewStartingIndex].Key}");
        };
    }
}
