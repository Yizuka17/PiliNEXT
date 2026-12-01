using Microsoft.Graphics.Canvas;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media.Imaging;
using PiliPiliNEXT.Core;
using Windows.Graphics.Imaging;
using Windows.Media.Playback;
using Windows.Storage;
using Windows.Storage.Pickers;
using Windows.Storage.Streams;
using WinRT.Interop;
using VirtualKey=Windows.System.VirtualKey;

namespace PiliPiliNEXT;
public sealed partial class MainWindow
{
    private CancellationTokenSource? _screenshotCapture;
    private byte[]? _screenshotPng;
    private string _screenshotName="";
    private bool _screenshotSaving;
    private void RefreshScreenshotButton()
    {
        ScreenshotButton.Visibility=VideoTimeline.ScreenshotButtonVisible(_store.Backup.Bool("showFsScreenshotBtn",true),_fullScreen||AppWindow.Presenter.Kind==Microsoft.UI.Windowing.AppWindowPresenterKind.CompactOverlay,PlayerControls.Visibility==Visibility.Visible,_controlsLocked)?Visibility.Visible:Visibility.Collapsed;
    }
    private void CancelScreenshotPreview()
    {
        _screenshotCapture?.Cancel();
        _screenshotPng=null;_screenshotName="";ScreenshotPreviewImage.Source=null;ScreenshotPreviewLayer.Visibility=Visibility.Collapsed;
    }
    private async void Screenshot_Click(object sender,RoutedEventArgs e)
    {
        if(_closed||_isHidden||_screenshotCapture is not null||_screenshotPng is not null||_screenshotSaving||_controlsLocked||_playerPhase!="Opened"||_playback.Player.Source is null)return;
        var player=_playback.Player;var session=player.PlaybackSession;
        var dimensions=VideoTimeline.ScreenshotSize(session.NaturalVideoWidth,session.NaturalVideoHeight);
        if(dimensions is not {} size){Tip("当前没有可截图的视频帧");return;}
        var version=_sourceVersion;var cid=_timelineLive?_liveRoom:_cid;var position=session.Position.TotalSeconds;
        using var cts=CancellationTokenSource.CreateLinkedTokenSource(_playerLoad?.Token??CancellationToken.None);
        _screenshotCapture=cts;var ct=cts.Token;Tip("截图中");
        try
        {
            using var seed=new SoftwareBitmap(BitmapPixelFormat.Bgra8,size.Width,size.Height,BitmapAlphaMode.Ignore);
            using var target=CanvasBitmap.CreateFromSoftwareBitmap(CanvasDevice.GetSharedDevice(),seed);
            try{player.CopyFrameToVideoSurface(target);}
            catch(System.Runtime.InteropServices.COMException) when(session.PlaybackState==MediaPlaybackState.Playing&&!player.IsVideoFrameServerEnabled)
            {
                // Normal composition remains the default. If a driver requires frame-server
                // mode, capture a single available frame and restore native rendering immediately.
                var ready=new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);var active=true;
                Windows.Foundation.TypedEventHandler<MediaPlayer,object> handler=(_,_)=>DispatcherQueue.TryEnqueue(()=>
                {
                    if(!active||ready.Task.IsCompleted||ct.IsCancellationRequested)return;
                    try{player.CopyFrameToVideoSurface(target);ready.TrySetResult(true);}catch(Exception ex){ready.TrySetException(ex);}
                });
                player.VideoFrameAvailable+=handler;
                try{player.IsVideoFrameServerEnabled=true;await ready.Task.WaitAsync(TimeSpan.FromSeconds(2),ct);}
                finally{active=false;player.VideoFrameAvailable-=handler;player.IsVideoFrameServerEnabled=false;}
            }
            ct.ThrowIfCancellationRequested();
            if(_closed||version!=_sourceVersion)return;
            using var encoded=new InMemoryRandomAccessStream();
            await target.SaveAsync(encoded,CanvasBitmapFileFormat.Png);
            ct.ThrowIfCancellationRequested();if(_closed||version!=_sourceVersion||encoded.Size==0||encoded.Size>96*1024*1024)return;
            using var reader=new DataReader(encoded.GetInputStreamAt(0));var count=await reader.LoadAsync((uint)encoded.Size);if(count!=encoded.Size)throw new EndOfStreamException();
            var bytes=new byte[(int)count];reader.ReadBytes(bytes);
            encoded.Seek(0);var preview=new BitmapImage{DecodePixelWidth=Math.Min(size.Width,700)};await preview.SetSourceAsync(encoded);
            ct.ThrowIfCancellationRequested();if(_closed||version!=_sourceVersion||_isHidden)return;
            _screenshotPng=bytes;_screenshotName=VideoTimeline.ScreenshotName(cid,position);
            ScreenshotPreviewImage.Source=preview;ScreenshotPreviewButton.MaxWidth=Math.Max(80,Math.Min(350,VideoSurface.ActualWidth/3));ScreenshotPreviewLayer.Visibility=Visibility.Visible;
            ScreenshotPreviewButton.Focus(FocusState.Programmatic);Tip("点击预览或按 Enter / S 保存截图");
        }
        catch(OperationCanceledException){}
        catch(Exception){if(!_closed&&!ct.IsCancellationRequested)Tip("截图失败，当前视频或解码器可能不支持帧复制");}
        finally{if(ReferenceEquals(_screenshotCapture,cts))_screenshotCapture=null;}
    }
    private void ScreenshotDismiss_Tapped(object sender,TappedRoutedEventArgs e){CancelScreenshotPreview();e.Handled=true;}
    private async void ScreenshotSave_Click(object sender,RoutedEventArgs e)=>await SaveScreenshotAsync();
    private async Task SaveScreenshotAsync()
    {
        if(_screenshotSaving||_screenshotPng is not {} bytes)return;
        _screenshotSaving=true;var name=_screenshotName;CancelScreenshotPreview();
        try
        {
            var picker=new FileSavePicker();InitializeWithWindow.Initialize(picker,WindowNative.GetWindowHandle(this));picker.FileTypeChoices.Add("PNG",[".png"]);picker.SuggestedFileName=name+".png";
            var file=await picker.PickSaveFileAsync();if(file is null){if(!_closed)Tip("取消保存");return;}
            await FileIO.WriteBytesAsync(file,bytes);if(!_closed)Tip("已保存");
        }
        catch(Exception){if(!_closed)Tip("保存失败");}
        finally{_screenshotSaving=false;}
    }
    private bool HandleScreenshotKey(KeyRoutedEventArgs e)
    {
        if(ScreenshotPreviewLayer.Visibility!=Visibility.Visible)return false;
        if(e.Key is VirtualKey.S or VirtualKey.Enter)_=SaveScreenshotAsync();
        else if(e.Key==VirtualKey.Escape)CancelScreenshotPreview();
        e.Handled=true;return true;
    }
}
