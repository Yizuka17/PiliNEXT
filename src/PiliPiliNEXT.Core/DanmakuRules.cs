using System.Collections.ObjectModel;
using System.Text.RegularExpressions;

namespace PiliPiliNEXT.Core;

public sealed record DanmakuRule(long Id,int Type,string Filter)
{public bool CanEdit=>Type!=2;}

// models/user/danmaku_rule.dart::RuleFilter (keyword is case sensitive; regex is not).
public sealed class DanmakuRuleSet
{
    public IReadOnlyList<DanmakuRule> Rules{get;}
    private readonly List<string> _keywords=[];
    private readonly List<Regex> _patterns=[];
    private readonly HashSet<string> _users=[];
    public DanmakuRuleSet(IEnumerable<DanmakuRule> rules)
    {
        Rules=rules.ToArray();foreach(var rule in Rules)
        {
            if(rule.Type==0)_keywords.Add(rule.Filter);
            else if(rule.Type==2)_users.Add(rule.Filter);
            else if(rule.Type==1){var pattern=rule.Filter.Length>=2&&rule.Filter[0]=='/'&&rule.Filter[^1]=='/'?rule.Filter[1..^1]:rule.Filter;try{_patterns.Add(new Regex(pattern,RegexOptions.IgnoreCase|RegexOptions.CultureInvariant,TimeSpan.FromMilliseconds(50)));}catch(ArgumentException){}}
        }
    }
    public bool Removes(Danmaku item)
    {
        if(_users.Contains(item.UserHash)||_keywords.Any(x=>item.Text.Contains(x,StringComparison.Ordinal)))return true;
        foreach(var pattern in _patterns){try{if(pattern.IsMatch(item.Text))return true;}catch(RegexMatchTimeoutException){}}
        return false;
    }
}

public sealed partial class BiliClient
{
    // http/danmaku_block.dart; pages/danmaku_block/controller.dart::danmakuFilterAdd.
    public async Task<List<DanmakuRule>> DanmakuRulesAsync(CancellationToken ct=default)
    {var data=await GetAsync("/x/dm/filter/user",ct:ct);return data["rule"].Items().Select(x=>new DanmakuRule(x.Long("id"),(int)x.Long("type"),x.Str("filter"))).ToList();}
    public async Task<DanmakuRule> AddDanmakuRuleAsync(int type,string filter,CancellationToken ct=default)
    {
        if(type is <0 or >2||string.IsNullOrEmpty(filter))throw new ArgumentException("输入内容不能为空。");
        if(type==2){if(!filter.All(char.IsAsciiDigit))throw new ArgumentException("请输入用户UID。");filter=DanmakuSegments.UserHash(filter);}
        var data=await PostAsync("/x/dm/filter/user/add",new(){["type"]=type.ToString(),["filter"]=filter},ct:ct);return new(data.Long("id"),(int)data.Long("type",type),data.Str("filter",filter));
    }
    public Task<System.Text.Json.Nodes.JsonNode> DeleteDanmakuRuleAsync(long id,CancellationToken ct=default)=>PostAsync("/x/dm/filter/user/del",new(){["ids"]=id.ToString()},ct:ct);
}

public sealed class DanmakuRuleController(BiliClient api)
{
    public ObservableCollection<DanmakuRule> Rules{get;}=[];
    public async Task LoadAsync(CancellationToken ct)
    {var rules=await api.DanmakuRulesAsync(ct);ct.ThrowIfCancellationRequested();Rules.Clear();foreach(var rule in rules)Rules.Add(rule);}
    public async Task DeleteAsync(DanmakuRule rule,CancellationToken ct)
    {await api.DeleteDanmakuRuleAsync(rule.Id,ct);Rules.Remove(rule);}
    public async Task AddAsync(int type,string filter,DanmakuRule? previous,CancellationToken ct)
    {
        if(previous is not null&&previous.Filter==filter)throw new ArgumentException("输入内容与上次相同。");
        if(string.IsNullOrEmpty(filter))throw new ArgumentException("输入内容不能为空。");
        if(previous is not null)await DeleteAsync(previous,ct);
        Rules.Add(await api.AddDanmakuRuleAsync(type,filter,ct));
    }
}
