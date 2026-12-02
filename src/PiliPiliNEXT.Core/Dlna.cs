using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using System.Text.Json.Nodes;
using System.Globalization;
namespace PiliPiliNEXT.Core;

public sealed record DlnaDevice(string Name,string Key,Uri Control,string Service);
public sealed record DlnaMedia(string Url,string Title);

public static class DlnaProtocol
{
    public const string Search="M-SEARCH * HTTP/1.1\r\nHOST: 239.255.255.250:1900\r\nMAN: \"ssdp:discover\"\r\nMX: 3\r\nST: urn:schemas-upnp-org:device:MediaRenderer:1\r\n\r\n";
    public static bool IsLocal(IPAddress ip)
    {
        if(ip.AddressFamily!=AddressFamily.InterNetwork)return false;
        var b=ip.GetAddressBytes();
        return b[0]==10||b[0]==172&&b[1]>=16&&b[1]<=31||b[0]==192&&b[1]==168||b[0]==169&&b[1]==254;
    }
    public static bool SamePeer(Uri uri,IPAddress peer)
        =>uri.IsAbsoluteUri&&uri.Scheme is "http" or "https"&&uri.UserInfo.Length==0&&IsLocal(peer)&&IPAddress.TryParse(uri.Host,out var ip)&&ip.Equals(peer);
    public static Uri? Location(string response,IPAddress peer)
    {
        if(response.Length>16384||!response.StartsWith("HTTP/1.1 200",StringComparison.OrdinalIgnoreCase))return null;
        foreach(var line in response.Split('\n'))
        {
            var colon=line.IndexOf(':');if(colon<0||!line[..colon].Trim().Equals("LOCATION",StringComparison.OrdinalIgnoreCase))continue;
            return Uri.TryCreate(line[(colon+1)..].Trim(),UriKind.Absolute,out var uri)&&SamePeer(uri,peer)?uri:null;
        }
        return null;
    }
    public static DlnaDevice? ParseDevice(string xml,Uri location,IPAddress peer)
    {
        using var reader=XmlReader.Create(new StringReader(xml),new XmlReaderSettings{DtdProcessing=DtdProcessing.Prohibit,XmlResolver=null,MaxCharactersInDocument=512*1024});
        var doc=XDocument.Load(reader);
        static string Field(XElement node,string key)=>node.Elements().FirstOrDefault(x=>x.Name.LocalName==key)?.Value.Trim()??"";
        var root=doc.Root;if(root is null||!SamePeer(location,peer))return null;
        var origin=Uri.TryCreate(Field(root,"URLBase"),UriKind.Absolute,out var baseUri)&&SamePeer(baseUri,peer)?baseUri:location;
        foreach(var device in root.Descendants().Where(x=>x.Name.LocalName=="device"))
        {
            if(!Field(device,"deviceType").StartsWith("urn:schemas-upnp-org:device:MediaRenderer:",StringComparison.Ordinal))continue;
            foreach(var service in device.Elements().Where(x=>x.Name.LocalName=="serviceList").Elements().Where(x=>x.Name.LocalName=="service"))
            {
                var type=Field(service,"serviceType");if(type!="urn:schemas-upnp-org:service:AVTransport:1"&&type!="urn:schemas-upnp-org:service:AVTransport:2"&&type!="urn:schemas-upnp-org:service:AVTransport:3")continue;
                if(!Uri.TryCreate(origin,Field(service,"controlURL"),out var control)||!SamePeer(control,peer))continue;
                var name=Field(device,"friendlyName");var udn=Field(device,"UDN");if(name.Length==0)name=peer.ToString();
                return new(name[..Math.Min(name.Length,128)],udn.Length>0?udn[..Math.Min(udn.Length,256)]:location.AbsoluteUri,control,type);
            }
        }
        return null;
    }
    public static bool MediaUrl(string url)=>Uri.TryCreate(url,UriKind.Absolute,out var uri)&&uri.Scheme is "https" or "http"&&uri.UserInfo.Length==0&&url.Length<=16384;
    public static DlnaMedia DecodeMedia(JsonNode data,string title)
    {
        var first=data["durl"].Items().FirstOrDefault()??throw new InvalidOperationException("不支持投屏");
        var urls=new[]{first.Str("url")}.Concat(first["backup_url"].Items().Select(x=>x.ToString()));
        var url=urls.FirstOrDefault(MediaUrl)??throw new InvalidOperationException("不支持投屏");
        return new(url,title);
    }
    public static string Metadata(DlnaMedia media)
    {
        if(!MediaUrl(media.Url))throw new ArgumentException("投屏地址无效");
        XNamespace didl="urn:schemas-upnp-org:metadata-1-0/DIDL-Lite/",dc="http://purl.org/dc/elements/1.1/",upnp="urn:schemas-upnp-org:metadata-1-0/upnp/";
        var title=media.Title.Length>256?media.Title[..256]:media.Title;
        return new XElement(didl+"DIDL-Lite",new XAttribute(XNamespace.Xmlns+"dc",dc),new XAttribute(XNamespace.Xmlns+"upnp",upnp),
            new XElement(didl+"item",new XAttribute("id","0"),new XAttribute("parentID","-1"),new XAttribute("restricted","1"),new XElement(dc+"title",title),new XElement(upnp+"class","object.item.videoItem"),new XElement(didl+"res",new XAttribute("protocolInfo","http-get:*:video/mp4:*"),media.Url))).ToString(SaveOptions.DisableFormatting);
    }
    public static string Envelope(string service,string action,params (string Name,string Value)[] args)
    {
        if(!service.StartsWith("urn:schemas-upnp-org:service:AVTransport:",StringComparison.Ordinal)||action is not ("SetAVTransportURI" or "Play" or "Pause"))throw new ArgumentException("无效的投屏操作");
        XNamespace soap="http://schemas.xmlsoap.org/soap/envelope/",av=service;
        return new XElement(soap+"Envelope",new XAttribute(XNamespace.Xmlns+"s",soap),new XAttribute(soap+"encodingStyle","http://schemas.xmlsoap.org/soap/encoding/"),
            new XElement(soap+"Body",new XElement(av+action,new XAttribute(XNamespace.Xmlns+"u",av),new XElement("InstanceID","0"),args.Select(x=>new XElement(x.Name,x.Value))))).ToString(SaveOptions.DisableFormatting);
    }
}
public sealed class DlnaSession:IDisposable
{
    private readonly HttpClient _http=new(new HttpClientHandler{UseCookies=false,AllowAutoRedirect=false,UseProxy=false}){Timeout=TimeSpan.FromSeconds(5)};
    private async Task<string> ReadAsync(HttpResponseMessage response,CancellationToken ct)
    {
        response.EnsureSuccessStatusCode();const int cap=512*1024;if(response.Content.Headers.ContentLength>cap)throw new FormatException("设备响应过大");
        await using var stream=await response.Content.ReadAsStreamAsync(ct);using var output=new MemoryStream();var buffer=new byte[8192];
        while(true){var n=await stream.ReadAsync(buffer,ct);if(n==0)break;if(output.Length+n>cap)throw new FormatException("设备响应过大");output.Write(buffer,0,n);}
        return Encoding.UTF8.GetString(output.ToArray());
    }
    public async Task DiscoverAsync(Action<DlnaDevice> found,CancellationToken ct)
    {
        using var deadline=CancellationTokenSource.CreateLinkedTokenSource(ct);deadline.CancelAfter(TimeSpan.FromSeconds(20));var token=deadline.Token;
        using var udp=new UdpClient(AddressFamily.InterNetwork);
        var message=Encoding.ASCII.GetBytes(DlnaProtocol.Search);
        var endpoint=new IPEndPoint(IPAddress.Parse("239.255.255.250"),1900);
        await udp.SendAsync(message.AsMemory(),endpoint,token);await udp.SendAsync(message.AsMemory(),endpoint,token);
        var seen=new HashSet<string>(StringComparer.Ordinal);var devices=new HashSet<string>(StringComparer.Ordinal);
        try
        {
            while(seen.Count<64)
            {
                var packet=await udp.ReceiveAsync(token);if(packet.Buffer.Length>16384)continue;
                var uri=DlnaProtocol.Location(Encoding.ASCII.GetString(packet.Buffer),packet.RemoteEndPoint.Address);if(uri is null||!seen.Add(uri.AbsoluteUri))continue;
                using var timeout=CancellationTokenSource.CreateLinkedTokenSource(token);timeout.CancelAfter(TimeSpan.FromSeconds(3));
                try
                {
                    using var response=await _http.GetAsync(uri,HttpCompletionOption.ResponseHeadersRead,timeout.Token);
                    var device=DlnaProtocol.ParseDevice(await ReadAsync(response,timeout.Token),uri,packet.RemoteEndPoint.Address);
                    if(device is not null&&devices.Add(device.Key)){token.ThrowIfCancellationRequested();found(device);}
                }
                catch(OperationCanceledException)when(token.IsCancellationRequested){throw;}
                catch(Exception){}
            }
        }
        catch(OperationCanceledException)when(!ct.IsCancellationRequested){}
        ct.ThrowIfCancellationRequested();
    }
    private async Task CommandAsync(DlnaDevice device,string action,CancellationToken ct,params (string Name,string Value)[] args)
    {
        if(!IPAddress.TryParse(device.Control.Host,out var peer)||!DlnaProtocol.SamePeer(device.Control,peer))throw new InvalidOperationException("设备地址无效");
        using var request=new HttpRequestMessage(HttpMethod.Post,device.Control){Content=new StringContent(DlnaProtocol.Envelope(device.Service,action,args),Encoding.UTF8,"text/xml")};
        request.Headers.TryAddWithoutValidation("SOAPACTION","\""+device.Service+"#"+action+"\"");
        using var response=await _http.SendAsync(request,HttpCompletionOption.ResponseHeadersRead,ct);response.EnsureSuccessStatusCode();
    }
    public async Task PlayAsync(DlnaDevice device,DlnaMedia media,CancellationToken ct)
    {
        await CommandAsync(device,"SetAVTransportURI",ct,("CurrentURI",media.Url),("CurrentURIMetaData",DlnaProtocol.Metadata(media)));
        await CommandAsync(device,"Play",ct,("Speed","1"));
    }
    public Task PauseAsync(DlnaDevice device,CancellationToken ct)=>CommandAsync(device,"Pause",ct);
    public void Dispose()=>_http.Dispose();
}
public sealed partial class BiliClient
{
    public async Task<DlnaMedia> CastMediaAsync(VideoDetails details,long cid,int quality,CancellationToken ct)
    {
        var part=details.Parts.FirstOrDefault(x=>x.Cid==cid);
        var episode=part?.EpisodeId??0;var id=episode>0?episode:part?.Aid is >0?part.Aid:details.Card.Aid;
        if(cid<=0||id<=0||details.Card.CourseId>0)throw new InvalidOperationException("不支持投屏");
        var query=new Dictionary<string,string>{{"actionKey","appkey"},{"cid",cid.ToString(CultureInfo.InvariantCulture)},{"fourk","1"},{"is_proj","1"},{"object_id",id.ToString(CultureInfo.InvariantCulture)},{"mobi_app","android"},{"platform","android"},{"playurl_type",episode>0?"2":"1"},{"protocol","0"},{"qn",(quality>0?quality:80).ToString(CultureInfo.InvariantCulture)}};
        if(!Incognito&&_backup.AccountFor(3)?.Str("accessKey") is {Length:>0} access){query["access_key"]=access;query["mobile_access_key"]=access;}
        query["appkey"]="dfca71928277209b";query["ts"]=DateTimeOffset.UtcNow.ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture);
        query["sign"]=Convert.ToHexStringLower(System.Security.Cryptography.MD5.HashData(Encoding.UTF8.GetBytes(Query(query.OrderBy(x=>x.Key,StringComparer.Ordinal))+"b5475a8825547a4fc26c7d518eaaa02e")));
        return DlnaProtocol.DecodeMedia(await GetAsync("/x/tv/playurl",query,role:3,ct:ct),details.Card.Title);
    }
}
