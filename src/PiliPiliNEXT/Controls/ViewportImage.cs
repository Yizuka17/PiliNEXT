using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;

namespace PiliPiliNEXT.Controls;

// Long image galleries keep their source layout, but decode only pictures inside the
// effective viewport. Recycled/hidden galleries release their decoded bitmap references.
public sealed class ViewportImage:UserControl
{
    private readonly Image _image=new(){Stretch=Stretch.UniformToFill};
    private bool _visible;
    private string _url="",_loadedUrl="";
    public string Url{get=>_url;set{_url=value;Update();}}
    public int DecodeWidth{get;set;}=480;
    public ViewportImage()
    {
        HorizontalContentAlignment=HorizontalAlignment.Stretch;VerticalContentAlignment=VerticalAlignment.Stretch;Content=_image;
        EffectiveViewportChanged+=(_,args)=>{var rect=args.EffectiveViewport;_visible=rect.Width>0&&rect.Height>0&&rect.Right>0&&rect.Bottom>0&&rect.X<ActualWidth&&rect.Y<ActualHeight;Update();};
        Unloaded+=(_,_)=>{_image.Source=null;_loadedUrl="";_visible=false;};
    }
    private void Update()
    {
        if(!_visible){_image.Source=null;_loadedUrl="";return;}if(_loadedUrl==_url)return;
        _image.Source=Uri.TryCreate(_url,UriKind.Absolute,out var uri)?new BitmapImage(uri){DecodePixelWidth=DecodeWidth}:null;_loadedUrl=_url;
    }
}
