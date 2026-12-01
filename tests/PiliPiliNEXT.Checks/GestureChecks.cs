using PiliPiliNEXT.Core;

internal static class GestureChecks
{
    public static int Run()
    {
        var failures=0;void Check(bool condition,string label){Console.WriteLine((condition?"PASS ":"FAIL ")+label);if(!condition)failures++;}
        Check(PlayerGesturePolicy.DoubleTap(true,1,100,true,false,false)==PlayerDoubleTap.Fullscreen,"desktop mouse double click uses fullscreen independent of touch quarter");
        Check(PlayerGesturePolicy.DoubleTap(false,24,100,true,false,false)==PlayerDoubleTap.Backward&&PlayerGesturePolicy.DoubleTap(false,25,100,true,false,false)==PlayerDoubleTap.TogglePlay&&PlayerGesturePolicy.DoubleTap(false,75,100,true,false,false)==PlayerDoubleTap.Forward,"touch double tap retains quarter/center/quarter source boundaries");
        Check(PlayerGesturePolicy.DoubleTap(false,90,100,false,false,false)==PlayerDoubleTap.TogglePlay&&PlayerGesturePolicy.DoubleTap(false,90,100,true,true,false)==PlayerDoubleTap.Disabled,"touch quick-seek setting and live exclusion retain source semantics");
        Check(PlayerGesturePolicy.Pan(2,1,0,100,true,true,true)==PlayerPan.Pending&&PlayerGesturePolicy.Pan(4,1,0,100,true,true,true)==PlayerPan.Seek,"pan waits until source three-to-one direction lock threshold");
        Check(PlayerGesturePolicy.Pan(1,4,10,100,true,true,true)==PlayerPan.Brightness&&PlayerGesturePolicy.Pan(1,4,10,100,false,true,true)==PlayerPan.Volume,"unsupported desktop brightness falls back to volume");
        Check(PlayerGesturePolicy.Pan(1,4,50,100,true,true,true)==PlayerPan.Fullscreen&&PlayerGesturePolicy.Pan(1,4,50,100,true,true,false)==PlayerPan.Disabled,"center pan follows fullscreen setting independently of volume setting");
        Check(PlayerGesturePolicy.SeekTarget(50,100,100,1000,90,false)==140&&PlayerGesturePolicy.SeekTarget(50,100,100,1000,25,true)==300&&PlayerGesturePolicy.SeekTarget(50,-100,100,1000,90,false)==0,"pan uses source absolute/relative slider duration and clamps bounds");
        var settings=new BackupDocument();settings.ImportSettings("""{"setting":{"danmakuFontScale":2,"danmakuFontScaleFS":3,"danmakuBlockType":[2,4,6],"fontWeight":5,"danmakuLineHeight":1.8},"video":{}}""");
        var normal=DanmakuPreferences.From(settings);var full=DanmakuPreferences.From(settings,true);
        Check(normal.FontSize==30&&full.FontSize==45&&normal is {HideScroll:true,HideBottom:true,HideTop:false,HideColored:true,FontWeight:5,LineHeight:1.8},"danmaku imported settings preserve original scale, block-type ids and font-weight alias");
        var defaults=DanmakuPreferences.From(new(),true);Check(defaults.FontSize==25.5&&defaults.Duration==7&&defaults.Area==.5,"danmaku desktop fullscreen defaults match source preferences");
        Check(PlayerGesturePolicy.ShortTransport(269)&&!PlayerGesturePolicy.ShortTransport(270),"short video exposes advanced transport controls on demand instead of covering the whole gesture surface");
        Check(PlayerGesturePolicy.DoubleTap(false,50,100,true,false,true)==PlayerDoubleTap.Disabled,"locked player rejects touch double tap");
        Check(PlayerGesturePolicy.CompactControls(619)&&!PlayerGesturePolicy.CompactControls(620),"compact transport hides the wide volume slider before it crowds touch targets");
        Check(!PlayerGesturePolicy.IsScaleGesture(1.01)&&PlayerGesturePolicy.IsScaleGesture(1.1)&&PlayerGesturePolicy.IsScaleGesture(.9),"pinch threshold avoids interpreting translation jitter as zoom");
        Check(PlayerGesturePolicy.Scale(.5,true)==.75&&PlayerGesturePolicy.Scale(.5,false)==1&&PlayerGesturePolicy.Scale(3,true)==2,"pinch limits preserve the original optional shrink and maximum scale");
        return failures;
    }
}
