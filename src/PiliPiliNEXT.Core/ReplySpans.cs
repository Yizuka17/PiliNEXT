using System.Globalization;
using System.Text.RegularExpressions;

namespace PiliPiliNEXT.Core;

public enum ReplySpanKind{Text,Link,Emote,Seek,Vote}
public sealed record ReplySpan(ReplySpanKind Kind,string Text,string Url="",double Size=20,double Seconds=0,long Vote=0,string PrefixIcon="");
public static class ReplySpans
{
    private const string UrlPattern=@"https?://[-A-Za-z0-9+&@#/%?=~_|!:,.;]+[-A-Za-z0-9+&@#/%=~_|]";
    private const string TimePattern=@"(?:\d+[:：])?\d+[:：]\d+";
    // reply_item_grpc.dart::_buildMessage, including source token precedence, first
    // titled URL occurrence, notes promoted to the start and bounded video timestamps.
    public static List<ReplySpan> Build(ReplyText content,ReplyFlags flags,bool wordSearch=false,double? duration=null)
    {
        var tokens=content.Emotes.Keys.Concat(content.Topics.Keys.Select(x=>"#"+x+"#")).Concat(content.Mentions.Keys.Select(x=>"@"+x)).Concat(content.Urls.Keys).Where(x=>x.Length>0).ToList();
        if(tokens.Count>5000)throw new FormatException("评论文本标签过多。");var pattern=string.Join('|',tokens.Select(Regex.Escape).Concat(new[]{TimePattern,@"\{vote:\d+?\}",UrlPattern}));var regex=new Regex(pattern,RegexOptions.CultureInvariant,TimeSpan.FromMilliseconds(100));
        var output=new List<ReplySpan>();var notes=new List<ReplySpan>();var matched=new HashSet<string>();var last=0;var hasNote=false;
        foreach(Match match in regex.Matches(content.Message))
        {
            if(match.Index>last)output.Add(new(ReplySpanKind.Text,content.Message[last..match.Index]));var text=match.Value;last=match.Index+match.Length;
            if(content.Emotes.TryGetValue(text,out var emote))output.Add(new(ReplySpanKind.Emote,text,emote.Url,Math.Clamp(emote.Size*20,12,160)));
            else if(text.StartsWith('@')&&content.Mentions.TryGetValue(text[1..],out var mid))output.Add(new(ReplySpanKind.Link,text,"https://space.bilibili.com/"+mid));
            else if(text.StartsWith("{vote:",StringComparison.Ordinal))output.Add(new(ReplySpanKind.Vote,"投票: "+content.VoteTitle,Vote:content.VoteId));
            else if(Regex.IsMatch(text,"^"+TimePattern+"$",RegexOptions.CultureInvariant,TimeSpan.FromMilliseconds(50)))
            {
                var normalized=text.Replace('：',':');var seconds=0d;foreach(var piece in normalized.Split(':')){if(!double.TryParse(piece,NumberStyles.None,CultureInfo.InvariantCulture,out var number)){seconds=double.PositiveInfinity;break;}seconds=seconds*60+number;}
                output.Add(duration is {} maximum&&double.IsFinite(seconds)&&seconds<=maximum?new(ReplySpanKind.Seek," "+normalized+" ",Seconds:seconds):new(ReplySpanKind.Text,normalized));
            }
            else if(content.Urls.TryGetValue(text,out var url)&&matched.Add(text))
            {
                if(url.WordSearch&&!wordSearch){output.Add(new(ReplySpanKind.Text,text));continue;}
                var destination=url.WordSearch?"bilibili://search?keyword="+Uri.EscapeDataString(url.Title):text;
                if(Regex.IsMatch(text,@"^(av|BV)[0-9A-Za-z]+$",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant,TimeSpan.FromMilliseconds(50)))destination="https://www.bilibili.com/video/"+text;
                var article=Regex.Match(text,@"^cv(\d+)$|/read/cv(\d+)|note-app/view\?cvid=(\d+)",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant,TimeSpan.FromMilliseconds(50));if(article.Success)destination="https://www.bilibili.com/read/cv"+article.Groups.Cast<Group>().Skip(1).First(x=>x.Success).Value;
                var span=new ReplySpan(ReplySpanKind.Link,url.Note?"[笔记] ":url.Title,destination,PrefixIcon:url.Note?"":url.PrefixIcon);if(url.Note){notes.Add(span);hasNote=true;}else output.Add(span);
            }
            else if(text.Length>1&&text[0]=='#'&&text[^1]=='#'&&content.Topics.ContainsKey(text[1..^1]))output.Add(new(ReplySpanKind.Link,text,"bilibili://search?keyword="+Uri.EscapeDataString(text[1..^1])));
            else if(Regex.IsMatch(text,"^"+UrlPattern+"$",RegexOptions.CultureInvariant,TimeSpan.FromMilliseconds(50)))output.Add(new(ReplySpanKind.Link,text,text));
            else output.Add(new(ReplySpanKind.Text,text));
        }
        if(last<content.Message.Length)output.Add(new(ReplySpanKind.Text,content.Message[last..]));
        if(!hasNote&&flags.IsNote&&flags.NoteV2){var link=content.NoteUrl.Length>0?content.NoteUrl:content.OpusId.Length>0?"https://www.bilibili.com/opus/"+content.OpusId:"";notes.Add(new(link.Length>0?ReplySpanKind.Link:ReplySpanKind.Text,"[笔记] ",link));}
        if(notes.Count>0)output.InsertRange(0,notes);return output;
    }
}
