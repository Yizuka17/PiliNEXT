using System.Buffers.Binary;
using System.IO.Compression;
using System.Net;
using System.Net.Http.Headers;
using System.Text;

namespace PiliPiliNEXT.Core;

// Wire tags are translated from grpc/bilibili/community/service/dm/v1.pb.dart.
internal sealed class ProtoWriter
{
    private readonly MemoryStream _stream=new();
    private void Varint(ulong value){while(value>=128){_stream.WriteByte((byte)(value|128));value>>=7;}_stream.WriteByte((byte)value);}
    internal ProtoWriter Number(int field,long value){if(value!=0){Varint((ulong)(field<<3));Varint(unchecked((ulong)value));}return this;}
    internal ProtoWriter String(int field,string value){if(value.Length>0)Bytes(field,Encoding.UTF8.GetBytes(value));return this;}
    internal ProtoWriter Bytes(int field,byte[] value){Varint((ulong)((field<<3)|2));Varint((ulong)value.Length);_stream.Write(value);return this;}
    internal ProtoWriter PackedNumbers(int field,IEnumerable<long> values){var packed=new ProtoWriter();foreach(var value in values)packed.Varint(unchecked((ulong)value));return Bytes(field,packed.Build());}
    internal byte[] Build()=>_stream.ToArray();
}

internal ref struct ProtoReader(ReadOnlySpan<byte> bytes)
{
    private ReadOnlySpan<byte> _remaining=bytes;
    internal bool End=>_remaining.Length==0;
    internal ulong Number()
    {ulong value=0;for(var shift=0;shift<64;shift+=7){if(_remaining.Length==0)throw new FormatException("弹幕数据不完整。");var next=_remaining[0];_remaining=_remaining[1..];if(shift==63&&next>1)throw new FormatException("弹幕数值溢出。");value|=(ulong)(next&127)<<shift;if(next<128)return value;}throw new FormatException("弹幕数值溢出。");}
    internal (int Field,int Wire) Tag(){var value=Number();if(value<8||value>int.MaxValue)throw new FormatException("弹幕字段无效。");return((int)value>>3,(int)value&7);}
    internal ReadOnlySpan<byte> Bytes(){var length=Number();if(length>(ulong)_remaining.Length)throw new FormatException("弹幕数据不完整。");var value=_remaining[..(int)length];_remaining=_remaining[(int)length..];return value;}
    internal double Double(){if(_remaining.Length<8)throw new FormatException("协议数据不完整。");var value=BitConverter.Int64BitsToDouble(BinaryPrimitives.ReadInt64LittleEndian(_remaining[..8]));_remaining=_remaining[8..];return value;}
    internal void Skip(int wire)
    {switch(wire){case 0:Number();break;case 1:Advance(8);break;case 2:Bytes();break;case 5:Advance(4);break;default:throw new FormatException("弹幕字段类型不支持。");}}
    private void Advance(int count){if(_remaining.Length<count)throw new FormatException("弹幕数据不完整。");_remaining=_remaining[count..];}
}

public sealed partial class BiliClient
{
    // grpc/dm.dart::dmSegMobile; grpc/grpc_req.dart::request; utils/accounts/grpc_headers.dart.
    public async Task<List<Danmaku>> DanmakuSegmentAsync(long cid,int segment,CancellationToken ct=default)
    {
        if(cid<=0||segment<1)throw new ArgumentOutOfRangeException(nameof(segment));
        return DecodeDanmakuSegment(await GrpcUnaryAsync("/bilibili.community.service.dm.v1.DM/DmSegMobile",new ProtoWriter().Number(2,cid).Number(3,1).Number(4,segment).Build(),ct));
    }
    private async Task<byte[]> GrpcUnaryAsync(string path,byte[] proto,CancellationToken ct)
    {
        var frame=new byte[proto.Length+5];BinaryPrimitives.WriteInt32BigEndian(frame.AsSpan(1,4),proto.Length);proto.CopyTo(frame,5);
        using var request=new HttpRequestMessage(HttpMethod.Post,"https://app.bilibili.com"+path){Version=HttpVersion.Version20,VersionPolicy=HttpVersionPolicy.RequestVersionOrLower,Content=new ByteArrayContent(frame)};
        request.Content.Headers.ContentType=new MediaTypeHeaderValue("application/grpc");request.Headers.UserAgent.Clear();request.Headers.TryAddWithoutValidation("User-Agent","Mozilla/5.0 BiliDroid/2.0.1 (bbcallen@gmail.com) os/android model/android_hd mobi_app/android_hd build/2001100 channel/master innerVer/2001100 osVer/15 network/2");
        void Header(string key,string value)=>request.Headers.TryAddWithoutValidation(key,value);
        void BinaryHeader(string key,ProtoWriter value)=>Header(key,Convert.ToBase64String(value.Build()));
        var account=_backup.AccountFor(0);var token=account.Str("accessKey");var buvid=account.Str("buvid");if(token.Length>0)Header("authorization","identify_v1 "+token);Header("buvid",buvid);Header("grpc-encoding","gzip");Header("grpc-accept-encoding","gzip,identity");Header("gzip-accept-encoding","gzip,identity");Header("bili-http-engine","cronet");Header("x-bili-trace-id","11111111111111111111111111111111:1111111111111111:0:0");
        BinaryHeader("x-bili-network-bin",new ProtoWriter().Number(1,2));
        var locale=new ProtoWriter().String(1,"zh").String(2,"Hans").String(3,"CN").Build();BinaryHeader("x-bili-locale-bin",new ProtoWriter().Bytes(1,locale).Bytes(2,locale).String(4,"Asia/Shanghai"));
        BinaryHeader("x-bili-fawkes-req-bin",new ProtoWriter().String(1,"android_hd").String(2,"prod").String(3,Guid.NewGuid().ToString("N")[..8]));
        BinaryHeader("x-bili-device-bin",new ProtoWriter().Number(1,5).Number(2,2001100).String(3,buvid).String(4,"android_hd").String(5,"android").String(7,"master").String(8,"android").String(9,"android").String(10,"15").String(13,"2.0.1"));
        BinaryHeader("x-bili-metadata-bin",new ProtoWriter().String(1,token).String(2,"android_hd").String(3,"android").Number(4,2001100).String(5,"master").String(6,buvid).String(7,"android"));
        using var response=await _http.SendAsync(request,HttpCompletionOption.ResponseHeadersRead,ct);response.EnsureSuccessStatusCode();await using var stream=await response.Content.ReadAsStreamAsync(ct);var bytes=await ReadDanmakuBytesAsync(stream,ct);
        var status=response.TrailingHeaders.TryGetValues("grpc-status",out var trailers)?trailers.FirstOrDefault():response.Headers.TryGetValues("grpc-status",out var headers)?headers.FirstOrDefault():"0";
        if(status!="0")
        {
            var detail=response.TrailingHeaders.TryGetValues("grpc-status-details-bin",out var tailDetails)?tailDetails.FirstOrDefault():response.Headers.TryGetValues("grpc-status-details-bin",out var headerDetails)?headerDetails.FirstOrDefault():null;int? apiCode=null;string? message=null;
            if(detail is {Length:>0 and <65536})try{var decoded=ProtoFields.Read(Convert.FromBase64String(detail.PadRight((detail.Length+3)/4*4,'=')));var inner=decoded.Children(3).Select(x=>x.Child(2)).FirstOrDefault();if(inner?.Numbers.ContainsKey(1)==true)apiCode=unchecked((int)inner.Number(1));message=inner?.Text(2);if(message?.Length>4000)message=message[..4000];}catch(FormatException){}
            throw new BiliGrpcException(int.TryParse(status,out var code)?code:-1,apiCode,message);
        }
        if(bytes.Length<5)throw new FormatException("弹幕响应不完整。");var length=BinaryPrimitives.ReadInt32BigEndian(bytes.AsSpan(1,4));if(length<0||length>bytes.Length-5||length>16*1024*1024)throw new FormatException("弹幕响应长度无效。");
        if(bytes[0]==1){using var compressed=new MemoryStream(bytes,5,length);using var gzip=new GZipStream(compressed,CompressionMode.Decompress);return await ReadDanmakuBytesAsync(gzip,ct);}
        if(bytes[0]!=0)throw new FormatException("响应压缩方式不支持。");return bytes.AsSpan(5,length).ToArray();
    }
    private static async Task<byte[]> ReadDanmakuBytesAsync(Stream stream,CancellationToken ct)
    {using var output=new MemoryStream();var buffer=new byte[16384];int read;while((read=await stream.ReadAsync(buffer,ct))>0){if(output.Length+read>16*1024*1024)throw new FormatException("弹幕数据超过大小限制。");output.Write(buffer,0,read);}return output.ToArray();}
    public static List<Danmaku> DecodeDanmakuSegment(ReadOnlySpan<byte> bytes)
    {
        var result=new List<Danmaku>();var reader=new ProtoReader(bytes);
        while(!reader.End)
        {
            var (field,wire)=reader.Tag();if(field!=1||wire!=2){reader.Skip(wire);continue;}
            var item=new ProtoReader(reader.Bytes());long id=0;var progress=0;var mode=1;uint color=0xffffff;var text="";var user="";var weight=0;var colorful=0;
            while(!item.End)
            {
                var (tag,type)=item.Tag();
                if(type==0){var value=item.Number();switch(tag){case 1:id=unchecked((long)value);break;case 2:progress=unchecked((int)value);break;case 3:mode=(int)value;break;case 5:color=(uint)value;break;case 9:weight=(int)value;break;case 24:colorful=(int)value;break;}}
                else if(type==2){var data=item.Bytes();if(tag==6)user=Encoding.UTF8.GetString(data);else if(tag==7)text=Encoding.UTF8.GetString(data);}
                else item.Skip(type);
            }
            if(text.Length>0)result.Add(new(Math.Max(0,progress)/1000d,mode,color,text,id,weight,user,Colorful:colorful));
        }
        return result.OrderBy(x=>x.Time).ToList();
    }
}
