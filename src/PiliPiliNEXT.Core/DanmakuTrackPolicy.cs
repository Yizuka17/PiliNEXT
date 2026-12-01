namespace PiliPiliNEXT.Core;

// Port of canvas_danmaku/lib/danmaku_screen.dart: _calcTracks,
// _handleNormalDanmaku, _scrollCanAddToTrack, _staticCanAddToTrack.
public static class DanmakuTrackPolicy
{
    public static int TrackCount(double height,double area,double measuredLineHeight,bool safeArea=true)
    {
        if(!double.IsFinite(height)||!double.IsFinite(measuredLineHeight)||height<=0||measuredLineHeight<=0)return 0;
        var count=(int)Math.Clamp(Math.Floor(height*Math.Clamp(area,0,1)/measuredLineHeight),0,int.MaxValue);
        return Math.Max(0,count-(safeArea&&area>=1?1:0));
    }
    public static int FindTrack(int count,bool bottom,Func<int,bool> available)
    {
        for(var i=0;i<count;i++){var index=bottom?count-1-i:i;if(available(index))return index;}
        return -1;
    }
    public static bool CanScroll(double viewport,double previousX,double previousWidth,double width,bool fixedVelocity)
    {
        var right=previousX+previousWidth;
        if(right>viewport)return false;
        return fixedVelocity||previousWidth>=width||right*width<=viewport*(viewport-previousX);
    }
    public static double ScrollDuration(double viewport,double width,double duration,bool fixedVelocity)
        => fixedVelocity&&viewport>0?duration*(viewport+width)/viewport:duration;
    public static double ScrollX(double viewport,double width,double elapsed,double duration)
        =>viewport-(viewport+width)*Math.Clamp(elapsed/Math.Max(.001,duration),0,1);
    public static double StaticX(double viewport,double width)=>(viewport-width)/2;
}
