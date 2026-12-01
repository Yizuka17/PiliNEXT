using System.Net;
using System.Text;

namespace PiliPiliNEXT.Core;

// pages/webdav/webdav.dart: original directory and desktop backup filename.
public sealed record WebDavConfig(Uri BaseUri,string Username,string Password,string Directory)
{
    public static WebDavConfig From(BackupDocument backup)=>Create(backup.Text("webdavUri"),backup.Text("webdavUsername"),backup.Text("webdavPassword"),backup.Text("webdavDirectory","/"));
    public static WebDavConfig Create(string address,string username,string password,string directory)
    {
        if(!Uri.TryCreate(address.Trim(),UriKind.Absolute,out var uri)||uri.Scheme!="https"&&!(uri.Scheme=="http"&&uri.IsLoopback)||uri.UserInfo.Length>0||uri.Query.Length>0||uri.Fragment.Length>0)
            throw new FormatException("WebDAV 地址必须为 HTTPS（本机回环地址允许 HTTP），且不能包含账号、查询或片段。");
        if(directory.Split('/').Any(x=>x is "." or ".."||x.Contains('\\')))throw new FormatException("WebDAV 路径不能包含相对路径。");
        return new(new Uri(uri.AbsoluteUri.TrimEnd('/')+"/"),username,password,directory);
    }
    public string[] Segments=>Directory.Split('/',StringSplitOptions.RemoveEmptyEntries).Append("Pilipili").ToArray();
    public Uri Folder=>new(BaseUri,string.Join("/",Segments.Select(Uri.EscapeDataString))+"/");
    public Uri File=>new(Folder,"piliplus_settings_desktop.json");
}
public sealed class WebDavSettingsClient:IDisposable
{
    private const int MaxBytes=16*1024*1024;
    private readonly HttpClient _http;
    private readonly WebDavConfig _config;
    public WebDavSettingsClient(WebDavConfig config,HttpMessageHandler? handler=null)
    {
        _config=config;
        _http=new(handler??new HttpClientHandler{Credentials=new NetworkCredential(config.Username,config.Password),PreAuthenticate=true,AllowAutoRedirect=false,UseCookies=false}){Timeout=TimeSpan.FromSeconds(12)};
        _http.DefaultRequestHeaders.TryAddWithoutValidation("Accept-Charset","utf-8");
    }
    public async Task EnsureFolderAsync(CancellationToken ct)
    {
        var folder=_config.BaseUri;
        foreach(var segment in _config.Segments)
        {
            folder=new Uri(folder,Uri.EscapeDataString(segment)+"/");
            using var request=new HttpRequestMessage(new HttpMethod("MKCOL"),folder);
            using var response=await _http.SendAsync(request,HttpCompletionOption.ResponseHeadersRead,ct);
            if(response.StatusCode!=HttpStatusCode.MethodNotAllowed&&!response.IsSuccessStatusCode)throw new InvalidOperationException($"WebDAV 创建目录失败（HTTP {(int)response.StatusCode}）。");
        }
    }
    public async Task BackupAsync(string settings,CancellationToken ct)
    {
        if(Encoding.UTF8.GetByteCount(settings)>MaxBytes)throw new FormatException("设置备份超过 16 MB。");
        await EnsureFolderAsync(ct);
        using var content=new StringContent(settings,Encoding.UTF8,"application/json");
        using var response=await _http.PutAsync(_config.File,content,ct);
        if(!response.IsSuccessStatusCode)throw new InvalidOperationException($"WebDAV 备份失败（HTTP {(int)response.StatusCode}）。");
    }
    public async Task<string> RestoreAsync(CancellationToken ct)
    {
        using var response=await _http.GetAsync(_config.File,HttpCompletionOption.ResponseHeadersRead,ct);
        if(!response.IsSuccessStatusCode)throw new InvalidOperationException($"WebDAV 恢复失败（HTTP {(int)response.StatusCode}）。");
        if(response.Content.Headers.ContentLength>MaxBytes)throw new FormatException("设置备份超过 16 MB。");
        using var stream=await response.Content.ReadAsStreamAsync(ct);using var buffer=new MemoryStream();var bytes=new byte[8192];
        while(true){var count=await stream.ReadAsync(bytes.AsMemory(),ct);if(count==0)break;if(buffer.Length+count>MaxBytes)throw new FormatException("设置备份超过 16 MB。");buffer.Write(bytes,0,count);}
        return Encoding.UTF8.GetString(buffer.ToArray());
    }
    public void Dispose()=>_http.Dispose();
}
