using System.Collections.ObjectModel;
using System.Text.RegularExpressions;

namespace PiliPiliNEXT.Core;

public enum ReplySort {Time=2,Hot=3}
public sealed record ReplyEmote(string Url,long Size,string JumpUrl,string Text);
public sealed record ReplyPicture(string Url,double Width,double Height);
public sealed record ReplyUrl(string Title,string AppUrl,string PcUrl,bool Goods,bool WordSearch=false,string PrefixIcon="",bool Note=false);
public sealed record ReplyAuthor(long Mid,string Name,string Face,int Level,int VipType,int VipStatus,int OfficialType,string Pendant,string Card,string CardNumber,string CardColor,string MedalName,int MedalLevel,long MedalColor,bool Senior)
{public long MedalNameColor{get;init;}}
public sealed record ReplyText(string Message,Dictionary<string,ReplyEmote> Emotes,Dictionary<string,long> Mentions,Dictionary<string,ReplyUrl> Urls,Dictionary<string,string> Topics,List<ReplyPicture> Pictures,byte[] Protocol)
{public long VoteId{get;init;}public string VoteTitle{get;init;}="";public string NoteUrl{get;init;}="";public string OpusId{get;init;}="";}
public sealed record ReplyFlags(long Action,bool UpLiked,bool UpReplied,bool IsUpTop,bool IsAdminTop,bool IsVoteTop,bool Folded,string Location,string SubEntry,string SubTitle,string TimeDescription,byte[] Protocol)
{public List<string> Labels{get;init;}=[];public bool IsNote{get;init;}public bool NoteV2{get;init;}public int TranslationSwitch{get;init;}public bool ShowTranslation{get;init;}}
public sealed record ReplyEntry(long Id,long Oid,int Type,long Mid,long Root,long Parent,long Dialog,long Likes,long Created,long ChildCount,ReplyText Content,ReplyAuthor Author,ReplyFlags Flags,List<ReplyEntry> Replies,ReplyText? Translation,byte[] Protocol)
{public override string ToString()=>Author.Name;}
public sealed record ReplySubject(long UpMid,long Count,bool ReadOnly,bool InputDisabled,string RootText,string ChildText,string Title,string EmptyText,byte[] Protocol);
public sealed record ReplyPage(List<ReplyEntry> Items,ReplyEntry? Root,ReplyEntry? UpTop,long Next,long Previous,bool End,ReplySubject Subject,ReplySort Sort,string SortText,string NextOffset,byte[] Protocol);

public sealed partial class BiliClient
{
    // grpc/reply.dart and generated main/community/reply/v1.pb.dart. MainList
    // deliberately uses CursorReq.next/mode; upstream does not send FeedPagination there.
    public async Task<ReplyPage> MainRepliesAsync(long oid,int type=1,ReplySort sort=ReplySort.Hot,long next=0,long locate=0,CancellationToken ct=default)
    {
        var cursor=new ProtoWriter().Number(1,next).Number(4,(int)sort);var request=new ProtoWriter().Number(1,oid).Number(2,type).Bytes(3,cursor.Build()).Number(6,locate);
        return FilterReplyPage(DecodeReplyPage(await GrpcUnaryAsync("/bilibili.main.community.reply.v1.Reply/MainList",request.Build(),ct),0));
    }
    public async Task<ReplyPage> ChildRepliesAsync(long oid,int type,long root,ReplySort sort=ReplySort.Hot,string? offset=null,long locate=0,CancellationToken ct=default)
    {
        var request=new ProtoWriter().Number(1,oid).Number(2,type).Number(3,root).Number(4,locate).Number(7,(int)sort);
        if(offset is not null)request.Bytes(8,new ProtoWriter().String(2,offset).Build());
        return FilterReplyPage(DecodeReplyPage(await GrpcUnaryAsync("/bilibili.main.community.reply.v1.Reply/DetailList",request.Build(),ct),1));
    }
    public async Task<ReplyPage> ReplyConversationAsync(long oid,int type,long root,long dialog,string? offset=null,CancellationToken ct=default)
    {
        var request=new ProtoWriter().Number(1,oid).Number(2,type).Number(3,root).Number(4,dialog);if(offset is not null)request.Bytes(6,new ProtoWriter().String(2,offset).Build());
        return FilterReplyPage(DecodeReplyPage(await GrpcUnaryAsync("/bilibili.main.community.reply.v1.Reply/DialogList",request.Build(),ct),2));
    }
    private ReplyPage FilterReplyPage(ReplyPage page)
    {
        var filter=new ReplyFilter(_backup,ReplyBlockedMids);var items=page.Items.Where(x=>!filter.Remove(x)).Select(x=>x with{Replies=x.Replies.Where(r=>!filter.Remove(r)).ToList()}).ToList();
        var root=page.Root is {} original?original with{Replies=original.Replies.Where(x=>!filter.Remove(x)).ToList()}:null;
        return page with{Items=root is not null?root.Replies:items,Root=root,UpTop=page.UpTop is {} top&&!filter.Remove(top)?top:null};
    }
    public static ReplyPage DecodeReplyPage(ReadOnlySpan<byte> bytes,int kind=0)
    {
        if(kind is <0 or >2)throw new ArgumentOutOfRangeException(nameof(kind));var page=ProtoFields.Read(bytes);var cursor=page.Child(1);var subjectBytes=page.Bytes(kind==0?3:2);var subject=ProtoFields.Read(subjectBytes);var subjectData=new ReplySubject(subject.Number(1),subject.Number(16),subject.Number(3)==1,subject.Number(13)==1,subject.Text(14),subject.Text(15),subject.Text(17),subject.Text(7),subjectBytes);var count=0;
        ReplyEntry? ReadOptional(int field)=>page.Data.ContainsKey(field)?ReadReply(page.Bytes(field),0,ref count):null;
        var root=kind==1?ReadOptional(3):null;var top=kind==0?ReadOptional(4):null;var items=new List<ReplyEntry>();
        if(root is not null)items.AddRange(root.Replies);else foreach(var raw in page.Data.GetValueOrDefault(kind==0?2:3)??[])items.Add(ReadReply(raw,0,ref count));
        var mode=page.Number(kind==0?18:6,cursor.Number(5,3));return new(items,root,top,cursor.Number(1),cursor.Number(2),cursor.Number(4)==1,subjectData,mode==2?ReplySort.Time:ReplySort.Hot,page.Text(kind==0?19:7),page.Child(kind==0?20:kind==1?8:5).Text(1),bytes.ToArray());
    }
    private static ReplyEntry ReadReply(byte[] bytes,int depth,ref int budget)
    {
        if(depth>12||++budget>5000)throw new FormatException("评论层级或数量超过限制。");var item=ProtoFields.Read(bytes);var author=item.Child(13);var member2=item.Child(15);var basic=member2.Child(1);var vip=member2.Child(3);var garb=member2.Child(4);var controlBytes=item.Bytes(14);var control=ProtoFields.Read(controlBytes);
        var person=new ReplyAuthor(author.Number(1,basic.Number(1)),author.Text(2) is {Length:>0} name?name:basic.Text(2),Json.ImageUrl(author.Text(4) is {Length:>0} face?face:basic.Text(4)),(int)author.Number(5,basic.Number(5)),(int)author.Number(7,vip.Number(1)),(int)author.Number(8,vip.Number(2)),(int)author.Number(6,-1),Json.ImageUrl(author.Text(11) is {Length:>0} pendant?pendant:garb.Text(1)),Json.ImageUrl(garb.Text(2)),garb.Text(5),garb.Text(6),author.Text(18),(int)author.Number(19),author.Number(20),author.Number(32)==1);
        person=person with{MedalNameColor=author.Number(27)};
        var flags=new ReplyFlags(control.Number(1),control.Number(2)==1,control.Number(3)==1,control.Number(12)==1,control.Number(13)==1,control.Number(14)==1,control.Number(11)==1,control.Text(25),control.Text(20),control.Text(21),control.Text(23),controlBytes){Labels=control.Children(19).Select(x=>x.Text(1)).ToList(),IsNote=control.Number(18)==1,NoteV2=control.Number(27)==1,TranslationSwitch=(int)control.Number(37),ShowTranslation=control.Number(100)==1};
        var children=new List<ReplyEntry>();foreach(var child in item.Data.GetValueOrDefault(1)??[])children.Add(ReadReply(child,depth+1,ref budget));
        return new(item.Number(2),item.Number(3),(int)item.Number(4),item.Number(5,person.Mid),item.Number(6),item.Number(7),item.Number(8),item.Number(9),item.Number(10),item.Number(11),ReadReplyText(item.Bytes(12)),person,flags,children,item.Data.ContainsKey(17)?ReadReplyText(item.Bytes(17)):null,bytes);
    }
    private static ReplyText ReadReplyText(byte[] bytes)
    {
        var content=ProtoFields.Read(bytes);var emotes=new Dictionary<string,ReplyEmote>();foreach(var pair in content.Children(3)){var data=pair.Child(2);emotes[pair.Text(1)]=new(Json.ImageUrl(data.Data.ContainsKey(9)?data.Text(9):data.Data.ContainsKey(7)?data.Text(7):data.Text(2)),data.Number(1),data.Text(3),data.Text(8));}
        var mentions=content.Children(7).GroupBy(x=>x.Text(1)).ToDictionary(g=>g.Key,g=>g.Last().Number(2));var topics=content.Children(4).GroupBy(x=>x.Text(1)).ToDictionary(g=>g.Key,g=>g.Last().Child(2).Text(1));
        var urls=new Dictionary<string,ReplyUrl>();foreach(var pair in content.Children(5)){var data=pair.Child(2);var extra=data.Child(10);urls[pair.Text(1)]=new(data.Text(1),data.Text(4),data.Text(13),extra.Number(5)==1||extra.Numbers.ContainsKey(1)||extra.Data.ContainsKey(2),extra.Number(4)==1,Json.ImageUrl(data.Text(3)),data.Text(7).StartsWith("{\"cvid",StringComparison.Ordinal));}
        var pictures=content.Children(9).Select(x=>new ReplyPicture(Json.ImageUrl(x.Text(1)),x.Reals.GetValueOrDefault(2),x.Reals.GetValueOrDefault(3))).ToList();var opus=content.Child(8).Child(2).Number(1);return new(content.Text(1),emotes,mentions,urls,topics,pictures,bytes){VoteId=content.Child(6).Number(1),VoteTitle=content.Child(6).Text(2),NoteUrl=content.Child(8).Child(1).Text(3),OpusId=opus>0?opus.ToString():""};
    }
}

// grpc/reply.dart::needRemoveGrpc,_blockAtOnlyReply. Keep precisely the source's
// token rules (space/newline and optional nested-reply prefix), not general Trim().
public sealed class ReplyFilter
{
    private readonly Regex? _pattern;
    private readonly bool _goods,_atOnly;
    private readonly int? _maximumAt;
    private readonly IReadOnlySet<long>? _blocked;
    public ReplyFilter(BackupDocument settings,IReadOnlySet<long>? blocked=null)
    {
        _blocked=blocked;_goods=settings.Bool("antiGoodsReply");_atOnly=settings.Bool("blockAtOnlyReply");if(int.TryParse(settings.Settings.Str("blockReplyAtCount"),out var maximum))_maximumAt=maximum;
        if(settings.Text("banWordForReply") is {Length:>0} pattern)try{_pattern=new(pattern,RegexOptions.IgnoreCase,TimeSpan.FromMilliseconds(100));}catch(ArgumentException){throw new FormatException("评论屏蔽词的正则表达式无效。");}
    }
    public bool Remove(ReplyEntry item)=>_blocked?.Contains(item.Mid)==true||_maximumAt is {} max&&item.Content.Mentions.Count>=max||_atOnly&&OnlyMentions(item)||_goods&&(item.Content.Urls.Values.Any(x=>x.Goods)||item.Content.Message.Contains("https://gaoneng.bilibili.com/tetris",StringComparison.Ordinal))||_pattern?.IsMatch(item.Content.Message)==true;
    private static bool OnlyMentions(ReplyEntry item)
    {
        var content=item.Content;if(content.Mentions.Count==0||content.Emotes.Count>0||content.Pictures.Count>0)return false;var text=content.Message;var index=item.Root!=item.Parent?text.IndexOf(':')+1:0;if(item.Root!=item.Parent&&index==0)return false;var found=false;
        while(index<text.Length){var c=text[index];if(c is ' ' or '\n'){index++;continue;}if(c!='@')return false;var start=++index;while(index<text.Length&&text[index] is not(' ' or '\n' or '@'))index++;if(index==start||!content.Mentions.ContainsKey(text[start..index]))return false;found=true;}return found;
    }
}

public sealed class ReplyController(BiliClient api,long oid,int type=1,ReplySort sort=ReplySort.Hot,long root=0,long dialog=0,long locate=0):IDisposable
{
    public long Oid=>oid;
    public int Type=>type;
    public ObservableCollection<ReplyEntry> Items{get;}=[];
    public ReplyPage? LastPage{get;private set;}
    public ReplySort Sort{get;private set;}=sort;
    public bool Ready{get;private set;}
    public bool Loading{get;private set;}
    public bool HasMore{get;private set;}=true;
    private long _next;
    private string? _offset;
    private int _generation;
    private CancellationTokenSource? _request;
    public async Task LoadAsync(CancellationToken ct,bool refresh=false)
    {
        if(Loading&&!refresh)return;if(Ready&&!HasMore&&!refresh)return;if(refresh){Cancel();Ready=false;HasMore=true;_next=0;_offset=null;Items.Clear();LastPage=null;}
        var version=++_generation;_request?.Dispose();_request=CancellationTokenSource.CreateLinkedTokenSource(ct);var token=_request.Token;Loading=true;
        try
        {
            var page=dialog>0?await api.ReplyConversationAsync(oid,type,root,dialog,_offset,token):root>0?await api.ChildRepliesAsync(oid,type,root,Sort,_offset,Ready?0:locate,token):await api.MainRepliesAsync(oid,type,Sort,_next,Ready?0:locate,token);
            token.ThrowIfCancellationRequested();if(version!=_generation)return;if(!Ready&&page.UpTop is {} pinned)Items.Add(pinned);foreach(var item in page.Items)if(!Items.Any(x=>x.Id==item.Id))Items.Add(item);
            HasMore=!page.End&&(root==0?page.Next!=_next:page.NextOffset.Length>0&&page.NextOffset!=_offset);_next=page.Next;_offset=page.NextOffset;LastPage=page;Ready=true;
        }
        finally{if(version==_generation)Loading=false;}
    }
    public async Task ChangeSortAsync(ReplySort value,CancellationToken ct=default){Sort=value;await LoadAsync(ct,true);}
    // common/reply_controller.dart::onReply; video/reply_reply/controller.dart::onReply.
    // Insert only into the matching feed; never count the same acknowledged ID twice.
    public bool InsertPublished(ReplyEntry entry,ReplyEntry? replyTo=null)
    {
        if(entry.Oid!=oid||entry.Type!=type||entry.Id<=0||Items.Any(x=>x.Id==entry.Id||x.Replies.Any(r=>r.Id==entry.Id)))return false;
        var threadRoot=replyTo is null?0:replyTo.Root>0?replyTo.Root:replyTo.Id;
        if(root==0)
        {
            if(replyTo is null)Items.Insert(Items.Count>0&&LastPage?.UpTop?.Id==Items[0].Id?1:0,entry);
            else
            {
                var parent=Items.FirstOrDefault(x=>x.Id==threadRoot);if(parent is null)return false;
                var changed=parent with{ChildCount=parent.ChildCount+1,Replies=[..parent.Replies,entry]};Update(changed);
            }
            if(LastPage is {} page)LastPage=page with{Subject=page.Subject with{Count=page.Subject.Count+1}};
        }
        else
        {
            if(root!=threadRoot||dialog>0&&entry.Dialog!=dialog)return false;
            if(LastPage?.Root is {} first)
            {
                if(first.Replies.Any(x=>x.Id==entry.Id))return false;
                LastPage=LastPage with{Root=first with{ChildCount=first.ChildCount+1,Replies=[..first.Replies,entry]}};
            }
            var index=replyTo is null?-1:Items.IndexOf(Items.FirstOrDefault(x=>x.Id==replyTo.Id)!);
            Items.Insert(index+1,entry);
        }
        return true;
    }
    public void Update(ReplyEntry entry)
    {
        ReplyEntry Replace(ReplyEntry current)=>current.Id==entry.Id?entry:current with{Replies=current.Replies.Select(Replace).ToList()};for(var i=0;i<Items.Count;i++)if(Items[i].Id==entry.Id||Items[i].Replies.Any(x=>x.Id==entry.Id))Items[i]=Replace(Items[i]);
        if(LastPage is {} page)LastPage=page with{Items=page.Items.Select(Replace).ToList(),Root=page.Root is {} parent?Replace(parent):null,UpTop=page.UpTop is {} top?Replace(top):null};
    }
    public void Remove(long id)
    {
        var removed=false;
        ReplyEntry Without(ReplyEntry item)
        {
            if(!item.Replies.Any(x=>x.Id==id))return item;
            return item with{Replies=item.Replies.Where(x=>x.Id!=id).ToList(),ChildCount=Math.Max(0,item.ChildCount-1)};
        }
        for(var i=Items.Count-1;i>=0;i--){var item=Items[i];if(item.Id==id){Items.RemoveAt(i);removed=true;}else{var changed=Without(item);if(!ReferenceEquals(changed,item)){Items[i]=changed;removed=true;}}}
        if(LastPage is {} page&&removed)
        {
            var first=page.Root is {} parent?Without(parent):null;
            if(first is not null&&ReferenceEquals(first,page.Root)&&root>0)first=first with{ChildCount=Math.Max(0,first.ChildCount-1)};
            LastPage=page with{Items=page.Items.Where(x=>x.Id!=id).Select(Without).ToList(),Root=first,UpTop=page.UpTop?.Id==id?null:page.UpTop is {} top?Without(top):null,Subject=root==0?page.Subject with{Count=Math.Max(0,page.Subject.Count-1)}:page.Subject};
        }
    }
    public void Cancel(){_generation++;_request?.Cancel();Loading=false;}
    public void Dispose(){Cancel();_request?.Dispose();}
}
