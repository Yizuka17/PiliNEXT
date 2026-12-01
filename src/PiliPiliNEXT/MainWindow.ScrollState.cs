using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace PiliPiliNEXT;

public sealed partial class MainWindow
{
    // Native lists may report zero extent during Loaded. Preserve the requested offset until
    // a measured layout is available rather than overwriting it with that transient zero.
    private static void RestoreNativeScroll(FrameworkElement element,double offset,Action<double> changed,CancellationToken ct)
    {
        if(FindScroll(element) is not {} scroll)return;
        var restoring=offset>0;
        scroll.ViewChanged+=(_,_)=>{if(!ct.IsCancellationRequested&&!restoring)changed(scroll.VerticalOffset);};
        if(!restoring)return;
        var lifetime=CancellationTokenSource.CreateLinkedTokenSource(ct);RoutedEventHandler unloaded=(_,_)=>lifetime.Cancel();element.Unloaded+=unloaded;
        async Task Restore()
        {
            try
            {
                var stable=0;await Task.Yield();
                for(var attempt=0;attempt<32;attempt++)
                {
                    lifetime.Token.ThrowIfCancellationRequested();
                    if(scroll.ViewportHeight>0&&scroll.ScrollableHeight>=offset)
                    {
                        if(Math.Abs(scroll.VerticalOffset-offset)>.5)scroll.ChangeView(null,offset,null,true);
                        await Task.Delay(16,lifetime.Token);
                        if(Math.Abs(scroll.VerticalOffset-offset)<1){if(++stable>=2){changed(scroll.VerticalOffset);return;}}else stable=0;
                    }
                    else await Task.Delay(16,lifetime.Token);
                }
                lifetime.Token.ThrowIfCancellationRequested();scroll.ChangeView(null,Math.Min(offset,scroll.ScrollableHeight),null,true);changed(scroll.VerticalOffset);
            }
            catch(OperationCanceledException){}
            finally{restoring=false;element.Unloaded-=unloaded;lifetime.Dispose();}
        }
        _=Restore();
    }
}
