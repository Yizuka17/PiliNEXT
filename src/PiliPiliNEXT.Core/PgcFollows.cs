using System.Collections.ObjectModel;

namespace PiliPiliNEXT.Core;

public sealed partial class BiliClient
{
    // http/video.dart::pgcUpdate,pgcDel.
    public async Task<string> SetPgcFollowStatusAsync(IEnumerable<long> ids,int status,CancellationToken ct=default)
    {if(status is <1 or >3)throw new ArgumentOutOfRangeException(nameof(status));var data=await PostAsync("/pgc/web/follow/status/update",new(){["season_id"]=string.Join(',',ids.Distinct()),["status"]=status.ToString()},ct:ct);return data.Str("toast","设置成功");}
    public async Task<string> RemovePgcFollowAsync(long id,CancellationToken ct=default)
    {var data=await PostAsync("/pgc/web/follow/del",new(){["season_id"]=id.ToString()},ct:ct);return data.Str("toast","已取消追番");}
}

// pages/fav/pgc/controller.dart: one controller for each type/status pair.
public sealed class PgcFollowController(BiliClient api,int type,int status):IDisposable
{
    public int Type=>type;
    public int Status=>status;
    public ObservableCollection<PgcCard> Cards{get;}=[];
    public HashSet<long> Selected{get;}=[];
    public bool Loading{get;private set;}
    public bool HasMore{get;private set;}=true;
    public long Total{get;private set;}
    private int _page=1;
    private long _generation;
    private CancellationTokenSource? _load;
    public void Cancel(){_generation++;_load?.Cancel();Loading=false;}
    public void Dispose(){Cancel();_load?.Dispose();}
    public async Task LoadAsync(CancellationToken ct,bool refresh=false)
    {
        if(refresh){Cancel();Cards.Clear();Selected.Clear();_page=1;HasMore=true;Total=0;}
        if(Loading||!HasMore)return;var generation=_generation;_load?.Dispose();_load=CancellationTokenSource.CreateLinkedTokenSource(ct);var token=_load.Token;Loading=true;
        try{var page=await api.PgcFollowsAsync(type,_page,status,token);token.ThrowIfCancellationRequested();if(generation!=_generation)return;var added=0;foreach(var card in page.Cards)if(!Cards.Any(x=>x.SeasonId==card.SeasonId)){Cards.Add(card);added++;}Total=page.Total;_page++;HasMore=added>0&&Cards.Count<Total;}
        finally{if(generation==_generation)Loading=false;}
    }
    public async Task<List<PgcCard>> MoveSelectedAsync(int target,CancellationToken ct)
    {
        if(target==status||Selected.Count==0)return[];var generation=_generation;var moved=Cards.Where(x=>Selected.Contains(x.SeasonId)).ToList();await api.SetPgcFollowStatusAsync(moved.Select(x=>x.SeasonId),target,ct);
        if(generation!=_generation)return[];foreach(var card in moved)Cards.Remove(card);Selected.Clear();Total=Math.Max(0,Total-moved.Count);return moved;
    }
    public async Task RemoveAsync(PgcCard card,CancellationToken ct)
    {var generation=_generation;await api.RemovePgcFollowAsync(card.SeasonId,ct);if(generation!=_generation)return;Cards.Remove(card);Selected.Remove(card.SeasonId);Total=Math.Max(0,Total-1);}
    public void Accept(IEnumerable<PgcCard> cards)
    {foreach(var card in cards.Reverse())if(!Cards.Any(x=>x.SeasonId==card.SeasonId)){Cards.Insert(0,card);Total++;}Selected.Clear();}
}
