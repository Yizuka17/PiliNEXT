using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using PiliPiliNEXT.Core;
using System.Globalization;
using Windows.Storage;
using Windows.Storage.Pickers;
using Windows.Storage.Streams;
using WinRT.Interop;
using PiliPiliNEXT.Controls;
namespace PiliPiliNEXT;
public sealed partial class MainWindow
{
    private Expander BuildVoteEditor(CancellationToken ct,Action<long,string> attached)
    {
        var account=_store.Backup.Mid();var created=DateTimeOffset.Now;long? id=null;bool busy=false;
        var panel=new StackPanel{Spacing=8};var type=new ComboBox{Header="投票类型",ItemsSource=new[]{"文字投票","图片投票"},SelectedIndex=0,HorizontalAlignment=HorizontalAlignment.Stretch};panel.Children.Add(type);var title=new TextBox{Header="投票标题",MaxLength=32};var desc=new TextBox{Header="投票说明",MaxLength=100,AcceptsReturn=true,TextWrapping=TextWrapping.Wrap};panel.Children.Add(title);panel.Children.Add(desc);
        var options=new StackPanel{Spacing=6};panel.Children.Add(options);var entries=new List<TextBox>();var images=new Dictionary<TextBox,string>();
        var choices=new ComboBox{Header="单选/多选",HorizontalAlignment=HorizontalAlignment.Stretch};
        var date=new CalendarDatePicker{Header="截止日期",MinDate=created,MaxDate=created.AddDays(90),Date=created.AddDays(1)};
        var time=new TimePicker{Header="截止时间",ClockIdentifier="24HourClock",Time=created.TimeOfDay};
        var add=new Button{Content="添加选项"};panel.Children.Add(add);panel.Children.Add(choices);panel.Children.Add(date);panel.Children.Add(time);
        var status=Text("发起投票后将插入动态内容。选择图片时会上传到哔哩哔哩。",12);status.TextWrapping=TextWrapping.Wrap;
        var save=new Button{Content="发起投票",HorizontalAlignment=HorizontalAlignment.Stretch};panel.Children.Add(save);panel.Children.Add(status);
        void Render()
        {
            var old=Math.Max(0,choices.SelectedIndex);options.Children.Clear();
            for(var i=0;i<entries.Count;i++)
            {
                var input=entries[i];input.Header="选项 "+(i+1);
                var row=new Grid{ColumnSpacing=6};row.ColumnDefinitions.Add(new(){Width=new(1,GridUnitType.Star)});row.ColumnDefinitions.Add(new(){Width=GridLength.Auto});
                // Detach the reused input from its previous row before reparenting.
                if(input.Parent is Grid previous)previous.Children.Remove(input);row.Children.Add(input);
                if(type.SelectedIndex==1){row.ColumnDefinitions.Add(new(){Width=GridLength.Auto});var image=new Button{Content=images.TryGetValue(input,out var url)?new ViewportImage{Url=url,Width=44,Height=44,DecodeWidth=88}:Text("选图",12)};Grid.SetColumn(image,2);row.Children.Add(image);image.Click+=async(_,_)=>{if(busy||ct.IsCancellationRequested||account!=_store.Backup.Mid())return;busy=true;save.IsEnabled=add.IsEnabled=type.IsEnabled=false;try{var picker=new FileOpenPicker();InitializeWithWindow.Initialize(picker,WindowNative.GetWindowHandle(this));foreach(var ext in new[]{".png",".jpg",".jpeg",".webp",".bmp"})picker.FileTypeFilter.Add(ext);var file=await picker.PickSingleFileAsync();if(file is null||ct.IsCancellationRequested||account!=_store.Backup.Mid())return;if((await file.GetBasicPropertiesAsync()).Size>MemberExtras.AvatarLimit)throw new ArgumentException("图片文件过大");var buffer=await FileIO.ReadBufferAsync(file);if(buffer.Length>MemberExtras.AvatarLimit)throw new ArgumentException("图片文件过大");using var reader=DataReader.FromBuffer(buffer);var bytes=new byte[(int)buffer.Length];reader.ReadBytes(bytes);if(account!=_store.Backup.Mid()||ct.IsCancellationRequested)return;var uploaded=await _api.UploadVoteImageAsync(bytes,ct);if(!ct.IsCancellationRequested&&account==_store.Backup.Mid()&&entries.Contains(input)){images[input]=uploaded;status.Text="图片上传成功";}}catch(OperationCanceledException){}catch(Exception ex){if(!ct.IsCancellationRequested)status.Text=Friendly(ex);}finally{busy=false;if(!ct.IsCancellationRequested){save.IsEnabled=type.IsEnabled=true;Render();}}};}
                var remove=new Button{Content="删除",IsEnabled=entries.Count>2,VerticalAlignment=VerticalAlignment.Bottom};remove.Click+=(_,_)=>{if(!busy&&entries.Count>2){entries.Remove(input);images.Remove(input);Render();}};Grid.SetColumn(remove,1);row.Children.Add(remove);options.Children.Add(row);
            }
            choices.ItemsSource=Enumerable.Range(1,entries.Count).Select(n=>n==1?"单选":"最多选 "+n+" 项").ToArray();choices.SelectedIndex=Math.Min(old,entries.Count-1);add.IsEnabled=entries.Count<20&&!busy;
        }
        void Add(){if(entries.Count<20){entries.Add(new TextBox{MaxLength=20,PlaceholderText="选项内容，最多20字"});Render();}}
        Add();Add();add.Click+=(_,_)=>{if(!busy)Add();};type.SelectionChanged+=(_,_)=>Render();
        save.Click+=async(_,_)=>{
            if(busy||ct.IsCancellationRequested||account!=_store.Backup.Mid()||_api.Incognito||!_api.HasMainAccount)return;
            if(date.Date is not {} day){status.Text="请选择截止日期";return;}
            var deadline=new DateTimeOffset(day.Date+time.Time);var draft=new VoteDraft(title.Text,desc.Text,type.SelectedIndex,choices.SelectedIndex+1,deadline,entries.Select(x=>new VoteOptionDraft(x.Text,images.GetValueOrDefault(x,""))).ToArray(),id);
            try{_=RemainingRoutes.VotePayload(draft,long.Parse(account),DateTimeOffset.Now);}
            catch(Exception ex){status.Text=Friendly(ex);return;}
            // This is a distinct server-side write, explicitly requested by the save button.
            busy=true;save.IsEnabled=add.IsEnabled=type.IsEnabled=false;status.Text="正在提交…";
            try{var result=await _api.SaveVoteAsync(draft,ct);if(ct.IsCancellationRequested||account!=_store.Backup.Mid())return;id=result;attached(result,draft.Title);save.Content="更新投票";status.Text="已插入投票："+draft.Title;}
            catch(OperationCanceledException){}catch(Exception ex){if(!ct.IsCancellationRequested)status.Text=Friendly(ex);}
            finally{busy=false;if(!ct.IsCancellationRequested){save.IsEnabled=type.IsEnabled=true;add.IsEnabled=entries.Count<20;}}
        };
        return new Expander{Header="发起投票",Content=panel,HorizontalAlignment=HorizontalAlignment.Stretch};
    }
}
