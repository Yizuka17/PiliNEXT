using System.Text.Json.Nodes;

namespace PiliPiliNEXT.Core;

public sealed record VoteChoice(int Id,string Description,string Image,long Count);
public sealed record FolloweeVote(long Mid,string Name,string Face,List<int> Votes);
public sealed record DynamicVote(long Id,string Title,string Description,string Name,string Face,long Mid,long EndsAt,int MaximumChoices,int Type,long Participants,List<VoteChoice> Choices,HashSet<int> MyVotes)
{
    internal static DynamicVote From(JsonNode data,bool separated)
    {
        var vote=separated?data["vote_info"]??new JsonObject():data;var choices=vote["options"].Items().Select(x=>new VoteChoice((int)x.Long("opt_idx"),x.Str("opt_desc"),Json.ImageUrl(x.Str("img_url")),x.Long("cnt"))).ToList();var selected=(separated?data:vote)["my_votes"].Items().Select(x=>int.TryParse(x.ToString(),out var id)?id:0).ToHashSet();
        return new(vote.Long("vote_id"),vote.Str("title"),vote.Str("desc"),vote.Str("name"),Json.ImageUrl(vote.Str("face")),vote.Long("vote_publisher",vote.Long("uid")),vote.Long("end_time"),(int)vote.Long("choice_cnt",choices.Count),(int)vote.Long("type"),vote.Long("join_num"),choices,selected);
    }
}
public sealed partial class BiliClient
{
    public async Task<List<FolloweeVote>> FolloweeVotesAsync(long id,CancellationToken ct=default)
    {var data=await GetAsync("https://api.vc.bilibili.com/vote_svr/v1/vote_svr/followee_votes",new(){["vote_id"]=id.ToString()},ct:ct);return data["votes"].Items().Select(x=>new FolloweeVote(x.Long("uid"),x.Str("name"),Json.ImageUrl(x.Str("face")),x["votes"].Items().Select(v=>int.Parse(v.ToString())).ToList())).ToList();}
    public async Task<DynamicVote> VoteInfoAsync(long id,CancellationToken ct=default)
    {var result=DynamicVote.From(await GetAsync("/x/vote/vote_info",new(){["vote_id"]=id.ToString()},ct:ct),true);if(result.Id==0)throw new InvalidOperationException("无效的投票id");return result;}
    public async Task<DynamicVote> SubmitVoteAsync(long id,IEnumerable<int> options,bool anonymous,long dynamicId=0,CancellationToken ct=default)
    {
        var choices=options.Distinct().ToArray();if(choices.Length==0)throw new ArgumentException("请选择投票选项。",nameof(options));
        var data=await PostJsonAsync("/x/vote/do_vote",new(){["vote_id"]=id,["votes"]=new JsonArray(choices.Select(x=>JsonValue.Create(x)).ToArray<JsonNode?>()),["voter_uid"]=long.Parse(_backup.Mid()),["status"]=anonymous?1:0,["op_bit"]=0,["dynamic_id"]=dynamicId,["csrf_token"]=_backup.Csrf(),["csrf"]=_backup.Csrf()},ct);return DynamicVote.From(data["vote_info"]??data,false);
    }
    public Task<JsonNode> ClickDynamicReserveAsync(JsonNode reserve,string dynamicId,CancellationToken ct=default)
    {
        var data=new JsonObject{["dynamic_id_str"]=dynamicId};foreach(var (target,value) in new[]{("reserve_id",reserve["rid"]),("cur_btn_status",reserve["button"]?["status"]),("reserve_total",reserve["reserve_total"])})if(value is not null)data[target]=value.DeepClone();return PostJsonAsync("/x/dynamic/feed/reserve/click",data,ct);
    }
}
// dynamics/widgets/vote.dart::_onSelected and submit: failed writes retain the draft.
public sealed class VoteController(BiliClient api,DynamicVote vote,long dynamicId=0)
{
    public DynamicVote Vote{get;private set;}=vote;
    private readonly List<int> _selected=vote.MyVotes.ToList();
    public IReadOnlyList<int> Selected=>_selected;
    public bool Submitted{get;private set;}
    public bool Busy{get;private set;}
    public bool Enabled=>!Submitted&&Vote.MyVotes.Count==0&&Vote.EndsAt>DateTimeOffset.UtcNow.ToUnixTimeSeconds();
    public void Select(int id,bool selected)
    {
        if(!Enabled||Busy)return;if(!Vote.Choices.Any(x=>x.Id==id))throw new ArgumentOutOfRangeException(nameof(id));if(!selected){_selected.Remove(id);return;}
        if(_selected.Contains(id)||Vote.MaximumChoices<=0)return;if(_selected.Count>=Vote.MaximumChoices)_selected.RemoveAt(0);_selected.Add(id);
    }
    public async Task SubmitAsync(bool anonymous,CancellationToken ct=default)
    {
        if(Busy||!Enabled)return;if(Selected.Count==0)throw new InvalidOperationException("请选择投票选项。");Busy=true;
        try{var result=await api.SubmitVoteAsync(Vote.Id,Selected,anonymous,dynamicId,ct);ct.ThrowIfCancellationRequested();Vote=result;Submitted=true;}
        finally{Busy=false;}
    }
}

// Mutate the cached source card only after an acknowledged response. Navigation cancellation
// leaves it untouched, as do failed writes; the same card can be rendered again after back.
public sealed class DynamicReserveController(BiliClient api,JsonNode reserve,string dynamicId)
{
    public bool Busy{get;private set;}
    public async Task ClickAsync(CancellationToken ct=default)
    {
        if(Busy)return;Busy=true;
        try
        {
            var result=await api.ClickDynamicReserveAsync(reserve,dynamicId,ct);ct.ThrowIfCancellationRequested();
            if(reserve["desc2"] is JsonObject desc&&result["desc_update"] is {} text)desc["text"]=text.DeepClone();
            if(result["reserve_update"] is {} total)reserve["reserve_total"]=total.DeepClone();
            if(reserve["button"] is JsonObject button&&result["final_btn_status"] is {} status)button["status"]=status.DeepClone();
        }
        finally{Busy=false;}
    }
}
