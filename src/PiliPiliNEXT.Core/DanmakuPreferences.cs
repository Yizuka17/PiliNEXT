namespace PiliPiliNEXT.Core;

// plugin/pl_player/utils/danmaku_options.dart::get and utils/storage_pref.dart.
public sealed record DanmakuPreferences(double FontSize,double Area,double Duration,double StaticDuration,double LineHeight,int FontWeight,bool HideScroll,bool HideTop,bool HideBottom,bool HideColored,bool StaticToScroll,int MinimumWeight=0,double StrokeWidth=2.5,bool FixedVelocity=false,bool MassiveMode=false)
{
    public static DanmakuPreferences From(BackupDocument backup,bool fullscreen=false)
    {
        var blocked=backup.Settings["danmakuBlockType"].Items().Select(x=>int.TryParse(x.ToString(),out var type)?type:-1).ToHashSet();
        return new(15*Math.Clamp(backup.Number(fullscreen?"danmakuFontScaleFS":"danmakuFontScale",fullscreen?1.7:1.4),.1,5),Math.Clamp(backup.Number("danmakuShowArea",.5),.1,1),Math.Clamp(backup.Number("danmakuDuration",7),1,30),Math.Clamp(backup.Number("danmakuStaticDuration",4),1,30),Math.Clamp(backup.Number("danmakuLineHeight",1.6),1,3),(int)Math.Clamp(backup.Number("danmakuFontWeight",backup.Number("fontWeight",6)),0,8),blocked.Contains(2),blocked.Contains(5),blocked.Contains(4),blocked.Contains(6),backup.Bool("danmakuStatic2Scroll"),(int)Math.Clamp(backup.Number("danmakuWeight"),0,11),Math.Clamp(backup.Number("danmakuStrokeWidth",2.5),0,5),backup.Bool("danmakuFixedV"),backup.Bool("danmakuMassiveMode"));
    }
}
