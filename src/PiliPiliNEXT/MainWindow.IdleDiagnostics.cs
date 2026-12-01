using System.Text.Json.Nodes;
using Microsoft.UI.Xaml.Controls;
using PiliPiliNEXT.Core;

namespace PiliPiliNEXT;

public sealed partial class MainWindow
{
    private async Task RunIdleDiagnosticsAsync()
    {
        var results=new JsonObject();
        async Task Sample(string name)
        {
            await Task.Delay(500);var layouts=0;void Layout(object? sender,object args)=>layouts++;Root.LayoutUpdated+=Layout;
            try
            {
                var process=System.Diagnostics.Process.GetCurrentProcess();var before=process.TotalProcessorTime;await Task.Delay(2000);process.Refresh();
                results[name]=new JsonObject{["cpuMillisecondsOver2Seconds"]=(process.TotalProcessorTime-before).TotalMilliseconds,["layouts"]=layouts,["activeProgressRings"]=ContentDescendants<ProgressRing>(Root).Count(x=>x.IsActive),["animatedImages"]=ContentDescendants<Image>(Root).Count(x=>x.Source is Microsoft.UI.Xaml.Media.Imaging.BitmapImage{IsAnimatedBitmap:true}),["playerTimerRunning"]=_playerTimer.IsRunning,["mediaSourcePresent"]=_playback.Player.Source is not null};
            }
            finally{Root.LayoutUpdated-=Layout;}
        }
        try
        {
            _store.BeginVerification();await Task.Delay(5000);await Sample("visibleHome");ShowPage(new Grid());await Sample("hiddenHome");
            foreach(var material in new[]{"Mica","Acrylic","Solid"}){_store.Preferences["material"]=material;ApplyAppearance();await Sample(material);}
        }
        catch(Exception ex){results["errorType"]=ex.GetType().Name;}
        finally
        {
            _store.RestoreVerification();ApplyAppearance();var args=Environment.GetCommandLineArgs();var index=Array.IndexOf(args,"--verify-idle-ui");var path=Path.GetFullPath(args[index+1]);Directory.CreateDirectory(Path.GetDirectoryName(path)!);File.WriteAllText(path,results.ToJsonString(BackupDocument.JsonOptions));if(args.Contains("--verify-exit"))await RequestShutdownAsync();
        }
    }
}
