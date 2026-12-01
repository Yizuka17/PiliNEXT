using System.Text.Json.Nodes;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using PiliPiliNEXT.Core;

namespace PiliPiliNEXT;

public sealed partial class MainWindow
{
    private void RecordPublishedReply(ReplyEntry reply)
    {
        if(_store.Bool("incognito")||!_store.Backup.Bool("saveReply",true))return;
        try
        {
            var rows=_store.ReadPrivateList("reply-records");var mid=_store.Backup.Mid();
            var row=new JsonObject{["account"]=mid,["id"]=reply.Id,["oid"]=reply.Oid,["type"]=reply.Type,["message"]=reply.Content.Message,["created"]=reply.Created,["bvid"]=_details?.Card.Aid==reply.Oid?_details.Card.Bvid:""};
            rows.Insert(0,row);while(rows.Count>500)rows.RemoveAt(rows.Count-1);_store.SavePrivateList("reply-records",rows);
        }
        catch(IOException){}catch(UnauthorizedAccessException){}
    }
    private void ForgetReplyRecord(long id)
    {
        try{var rows=_store.ReadPrivateList("reply-records");for(var i=rows.Count-1;i>=0;i--)if(rows[i].Long("id")==id&&rows[i].Str("account")==_store.Backup.Mid())rows.RemoveAt(i);_store.SavePrivateList("reply-records",rows);}
        catch(IOException){}catch(UnauthorizedAccessException){}
    }
    private void ShowReplyRecords()
    {
        BeginSourceRoute("评论记录");var panel=new StackPanel{Spacing=12,Padding=new(12)};
        void Render()
        {
            panel.Children.Clear();var rows=_store.ReadPrivateList("reply-records").Items().Where(x=>x.Str("account")==_store.Backup.Mid()).ToList();
            panel.Children.Add(AsyncButton("清空本机评论记录",async()=>{if(!await ConfirmLibraryAsync("清空评论记录","仅清除本机记录，不删除已发送的评论。"))return;foreach(var row in rows)ForgetReplyRecord(row.Long("id"));Render();}));
            if(rows.Count==0)panel.Children.Add(Text("暂无评论记录"));
            foreach(var row in rows)
            {
                var card=new StackPanel{Spacing=6};card.Children.Add(Text(row.Str("message"),15));
                if(row.Long("created") is >0 and <253402300799)card.Children.Add(Text(DateTimeOffset.FromUnixTimeSeconds(row.Long("created")).ToLocalTime().ToString("g"),12));
                var id=row.Long("id");var bvid=row.Str("bvid");if(bvid.Length>0)card.Children.Add(AsyncButton("打开视频",()=>OpenVideoAsync(new(bvid,row.Long("oid"),"","","",0,"",""))));
                card.Children.Add(ActionButton("移除记录",()=>{ForgetReplyRecord(id);Render();}));panel.Children.Add(Card(card));
            }
        }
        Render();ShowPage(Scroller(panel));
    }
}
