using AngleSharp.Dom;
using AngleSharp.Html.Parser;
using System.Globalization;
using System.Text.Json.Nodes;

namespace PiliPiliNEXT.Core;

// article/widgets/html_render.dart: parse legacy HTML into the same native paragraph model.
// The parser has no resource loader: HTML never executes script or makes hidden requests.
public static class ArticleHtml
{
    private sealed record InlineStyle(bool Bold=false,bool Italic=false,bool Strike=false,string? Link=null,double Size=16,string? Color=null);
    public static List<ArticleBlock> Parse(string html)
    {
        if(html.Length>8*1024*1024)throw new FormatException("专栏内容过大。");using var document=new HtmlParser().ParseDocument(html);var output=new List<ArticleBlock>();
        void Paragraph(JsonArray nodes,int type=1,bool center=false)
        {if(nodes.Count==0)return;output.Add(new(new JsonObject{["para_type"]=type,["align"]=center?1:0,[type==8?"heading":"text"]=new JsonObject{["nodes"]=nodes}}));}
        void Walk(INode parent,int depth=0,InlineStyle? inherited=null)
        {
            if(depth>32||output.Count>=5000)return;var nodes=new JsonArray();var style=inherited??new();
            void Flush(){Paragraph(nodes);nodes=new();}
            foreach(var child in parent.ChildNodes)
            {
                if(child is IElement element)
                {
                    var tag=element.LocalName;
                    if(tag is "script" or "style" or "iframe" or "object" or "noscript")continue;
                    if(tag=="img")
                    {
                        Flush();var src=Json.ImageUrl(element.GetAttribute("src")??element.GetAttribute("data-src")??"").Split('@')[0];if(src.Contains("/mall/"))continue;
                        if(Uri.TryCreate(src,UriKind.Absolute,out var uri)&&uri.Scheme=="https")output.Add(new(new JsonObject{["para_type"]=2,["pic"]=new JsonObject{["pics"]=new JsonArray(new JsonObject{["url"]=src})}}));continue;
                    }
                    if(tag=="hr"){Flush();output.Add(new(new JsonObject{["para_type"]=3}));continue;}
                    if(tag is "h1" or "h2" or "h3" or "h4" or "h5" or "h6")
                    {Flush();var heading=new JsonArray();Inline(element,heading,new(Bold:true,Size:tag is "h1" or "h2"?22:16),0);Paragraph(heading,8);continue;}
                    if(tag=="pre"){Flush();output.Add(new(new JsonObject{["para_type"]=7,["code"]=new JsonObject{["content"]=element.TextContent}}));continue;}
                    if(tag=="blockquote"){Flush();var quoted=new JsonArray();Inline(element,quoted,new(),0);Paragraph(quoted,4);continue;}
                    if(tag is "ul" or "ol")
                    {Flush();var number=0;foreach(var li in element.Children.Where(x=>x.LocalName=="li")){var item=new JsonArray();Word(item,tag=="ol"?++number+". ":"• ",new());Inline(li,item,new(),0);Paragraph(item);}continue;}
                    if(tag is "p" or "div" or "section" or "article" or "figure" or "figcaption" or "table" or "tr")
                    {Flush();if(element.QuerySelector("img,p,div,section,figure,h1,h2,h3,ul,ol,blockquote,pre,table") is not null)Walk(element,depth+1,StyleFor(element,style));else{var paragraph=new JsonArray();Inline(element,paragraph,style,0);Paragraph(paragraph,center:element.GetAttribute("style")?.Contains("text-align:center")==true||tag=="figcaption");}continue;}
                    if(element.QuerySelector("img") is not null){Flush();Walk(element,depth+1,StyleFor(element,style));continue;}
                }
                Inline(child,nodes,style,0);
            }
            Flush();
        }
        Walk(document.Body??document.DocumentElement!);return output;
    }
    private static void Word(JsonArray nodes,string text,InlineStyle style)
    {
        var format=new JsonObject{["bold"]=style.Bold,["italic"]=style.Italic,["strikethrough"]=style.Strike};
        if(style.Link is {} link)nodes.Add(new JsonObject{["rich"]=new JsonObject{["text"]=text,["jump_url"]=link,["style"]=format,["type"]="RICH_TEXT_NODE_TYPE_WEB"}});
        else nodes.Add(new JsonObject{["word"]=new JsonObject{["words"]=text,["font_size"]=style.Size,["color"]=style.Color,["style"]=format}});
    }
    private static void Inline(INode node,JsonArray output,InlineStyle style,int depth)
    {
        if(depth>32||output.Count>5000)return;if(node is IText text){Word(output,text.Data,style);return;}if(node is not IElement element)return;var tag=element.LocalName;if(tag is "script" or "style" or "iframe" or "object" or "noscript")return;if(tag=="br"){Word(output,"\n",style);return;}
        if(tag=="img")return;
        style=StyleFor(element,style);
        foreach(var child in element.ChildNodes)Inline(child,output,style,depth+1);
    }
    private static InlineStyle StyleFor(IElement element,InlineStyle style)
    {
        var tag=element.LocalName;style=style with{Bold=style.Bold||tag is "strong" or "b",Italic=style.Italic||tag is "em" or "i",Strike=style.Strike||tag is "del" or "s" or "strike",Link=tag=="a"?element.GetAttribute("href"):style.Link};
        foreach(var declaration in (element.GetAttribute("style")??"").Split(';')){var parts=declaration.Split(':',2);if(parts.Length!=2)continue;var value=parts[1].Trim();switch(parts[0].Trim()){case "font-size":if(double.TryParse(value.Replace("px",""),NumberStyles.Float,CultureInfo.InvariantCulture,out var size))style=style with{Size=Math.Clamp(size,8,72)};break;case "font-weight":if(value is "bold" or "600" or "700" or "800" or "900")style=style with{Bold=true};break;case "color":style=style with{Color=value};break;}}
        return style;
    }
}
