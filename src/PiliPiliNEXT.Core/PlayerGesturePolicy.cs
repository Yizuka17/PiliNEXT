namespace PiliPiliNEXT.Core;

public enum PlayerPan { Pending, Seek, Brightness, Volume, Fullscreen, Disabled }
public enum PlayerDoubleTap { TogglePlay, Fullscreen, Backward, Forward, Disabled }

// plugin/pl_player/view/view.dart::_onPanUpdate,onDoubleTapDownMobile,_onDoubleTapDown.
public static class PlayerGesturePolicy
{
    public static PlayerPan Pan(double dx,double dy,double x,double width,bool brightnessSupported,bool volumeEnabled,bool fullscreenEnabled)
    {
        if(dx*dx+dy*dy<1)return PlayerPan.Pending;
        if(Math.Abs(dx)>3*Math.Abs(dy))return PlayerPan.Seek;
        if(Math.Abs(dy)<=3*Math.Abs(dx))return PlayerPan.Pending;
        if(x>=width/3&&x<width*2/3)return fullscreenEnabled?PlayerPan.Fullscreen:PlayerPan.Disabled;
        if(!volumeEnabled)return PlayerPan.Disabled;
        return x<width/3&&brightnessSupported?PlayerPan.Brightness:PlayerPan.Volume;
    }
    public static PlayerDoubleTap DoubleTap(bool mouse,double x,double width,bool quickSeek,bool live,bool locked)
    {
        if(locked)return PlayerDoubleTap.Disabled;
        if(mouse)return PlayerDoubleTap.Fullscreen;
        if(live)return PlayerDoubleTap.Disabled;
        if(!quickSeek)return PlayerDoubleTap.TogglePlay;
        return x<width/4?PlayerDoubleTap.Backward:x>=width*3/4?PlayerDoubleTap.Forward:PlayerDoubleTap.TogglePlay;
    }
    public static double SeekTarget(double start,double dx,double width,double duration,double setting,bool relative)=>Math.Clamp(start+dx/Math.Max(1,width)*setting*(relative?duration/100:1),0,Math.Max(0,duration));
}
