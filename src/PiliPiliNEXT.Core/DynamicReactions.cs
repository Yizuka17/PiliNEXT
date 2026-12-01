using System.Text;
using System.Text.Json.Nodes;

namespace PiliPiliNEXT.Core;

public sealed record DynamicReaction(string Id,long Mid,string Name,string Face,string Date,string Sign,int Level,JsonNode Content,int VipType=0,int VipStatus=0,string Pendant="")
{public Uri? FaceUri=>Uri.TryCreate(Face,UriKind.Absolute,out var uri)?uri:null;public string Secondary=>Date.Length>0?Date:Sign;public bool HasContent=>Content["text"]?["nodes"] is JsonArray{Count:>0};public string LevelLabel=>"LV"+Level;public override string ToString()=>Name;}
public sealed record DynamicReactionPage(List<DynamicReaction> Items,bool HasMore,long Total,string Offset);

internal sealed class ProtoFields
{
    internal readonly Dictionary<int,List<byte[]>> Data=[];
    internal readonly Dictionary<int,long> Numbers=[];
    internal readonly Dictionary<int,double> Reals=[];
    internal static ProtoFields Read(ReadOnlySpan<byte> bytes)
    {
        var fields=new ProtoFields();var reader=new ProtoReader(bytes);var count=0;
        while(!reader.End){if(++count>20000)throw new FormatException("响应字段过多。");var(tag,wire)=reader.Tag();if(wire==0)fields.Numbers[tag]=unchecked((long)reader.Number());else if(wire==1)fields.Reals[tag]=reader.Double();else if(wire==2){if(!fields.Data.TryGetValue(tag,out var list))fields.Data[tag]=list=[];list.Add(reader.Bytes().ToArray());}else reader.Skip(wire);}return fields;
    }
    internal byte[] Bytes(int field)=>Data.GetValueOrDefault(field)?.FirstOrDefault()??[];
    internal string Text(int field)=>Encoding.UTF8.GetString(Bytes(field));
    internal long Number(int field,long fallback=0)=>Numbers.GetValueOrDefault(field,fallback);
    internal ProtoFields Child(int field)=>Read(Bytes(field));
    internal IEnumerable<ProtoFields> Children(int field)=>Data.GetValueOrDefault(field)?.Select(x=>Read(x))??[];
}
public sealed partial class BiliClient
{
    // grpc/dyn.dart::likeList,repostList; v2.pb.dart wire tags; common/dyn/*_list/widgets/item.dart.
    public async Task<DynamicReactionPage> DynamicReactionsAsync(string id,bool likes,string offset="",int page=1,CancellationToken ct=default)
    {
        var request=new ProtoWriter().String(1,id);if(likes){if(long.TryParse(offset,out var uid))request.Number(4,uid);request.Number(5,page);}else request.String(4,offset).Number(6,1); // RepostType.repost_general, not the wire default repost_hot.
        return DecodeDynamicReactions(await GrpcUnaryAsync("/bilibili.app.dynamic.v2.Dynamic/"+(likes?"LikeList":"RepostList"),request.Build(),ct),likes);
    }
    public static DynamicReactionPage DecodeDynamicReactions(ReadOnlySpan<byte> bytes,bool likes)
    {
        var root=ProtoFields.Read(bytes);var rows=new List<DynamicReaction>();var offset=likes?"":root.Text(2);
        static JsonObject Word(string text)=>new(){["word"]=new JsonObject{["words"]=text}};
        foreach(var raw in root.Children(1))
        {
            var author=likes?raw:raw.Children(3).FirstOrDefault(x=>x.Data.ContainsKey(2))?.Child(2);if(author is null)continue;var user=author.Child(3);var nodes=new JsonArray();var id="";
            if(!likes)
            {
                var extend=raw.Child(4);id=extend.Text(1);var modules=raw.Children(3).ToList();var summary=extend.Data.ContainsKey(20)?extend.Child(20):modules.FirstOrDefault(x=>x.Data.ContainsKey(30))?.Child(30);
                if(summary is not null)
                {
                    foreach(var node in summary.Child(2).Child(3).Children(1))
                    {
                        if(node.Data.ContainsKey(3))nodes.Add(Word(node.Child(3).Text(1)));
                        else if(node.Data.ContainsKey(4)){var emote=node.Child(4);nodes.Add(new JsonObject{["rich"]=new JsonObject{["type"]="RICH_TEXT_NODE_TYPE_EMOJI",["text"]=emote.Child(1).Text(1),["emoji"]=new JsonObject{["url"]=emote.Text(2),["size"]=1}}});}
                        else if(node.Data.ContainsKey(5)){var link=node.Child(5);nodes.Add(new JsonObject{["rich"]=new JsonObject{["text"]=link.Child(1).Text(1),["jump_url"]=link.Text(2)}});}else nodes.Add(Word(node.Text(2)));
                    }
                }
                else if(modules.FirstOrDefault(x=>x.Data.ContainsKey(4))?.Child(4) is {} desc)
                {
                    foreach(var part in desc.Children(1)){var text=part.Text(1);if(part.Number(2)==1)nodes.Add(Word(text));else nodes.Add(new JsonObject{["rich"]=new JsonObject{["text"]=text,["jump_url"]=part.Text(3),["orig_text"]=part.Text(10)}});}if(nodes.Count==0)nodes.Add(Word(desc.Text(3)));
                }
            }
            var vip=user.Child(5);rows.Add(new(id,author.Number(1,user.Number(1)),user.Text(2),Json.ImageUrl(user.Text(3)),author.Text(2),user.Text(11),(int)user.Number(10),new JsonObject{["para_type"]=1,["text"]=new JsonObject{["nodes"]=nodes}},(int)vip.Number(1),(int)vip.Number(2),Json.ImageUrl(user.Child(8).Text(3))));
        }
        if(likes)offset=rows.LastOrDefault()?.Mid.ToString()??"";return new(rows,root.Number(likes?2:3)==1,root.Number(likes?3:4),offset);
    }
}
