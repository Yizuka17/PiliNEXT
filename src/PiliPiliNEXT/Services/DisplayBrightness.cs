using System.Runtime.InteropServices;

namespace PiliPiliNEXT.Services;

// services/desktop_brightness.dart: probe the actual panel and coalesce WMI writes.
internal sealed class DisplayBrightness:IDisposable
{
    internal bool Supported{get;private set;}
    internal double Value{get;private set;}=1;
    private readonly object _sync=new();
    private string? _instance;
    private double? _pending;
    private bool _writing,_closed;
    internal async Task InitializeAsync()
    {
        var result=await Task.Run(()=>
        {
            object? locator=null,connection=null,rows=null;
            try
            {
                locator=Activator.CreateInstance(Type.GetTypeFromProgID("WbemScripting.SWbemLocator")!);connection=((dynamic)locator!).ConnectServer(".","root\\WMI");rows=((dynamic)connection).ExecQuery("SELECT InstanceName, CurrentBrightness FROM WmiMonitorBrightness WHERE Active=TRUE");
                foreach(var value in (System.Collections.IEnumerable)rows){try{return (Name:(string)((dynamic)value).InstanceName,Level:(double)((dynamic)value).CurrentBrightness/100);}finally{Release(value);}}
            }
            catch{}finally{Release(rows);Release(connection);Release(locator);}
            return (Name:(string?)null,Level:1d);
        });
        lock(_sync){if(_closed)return;_instance=result.Name;Value=result.Level;Supported=_instance is not null;}
    }
    internal void Set(double value)
    {
        lock(_sync){if(_closed||!Supported)return;_pending=Math.Clamp(value,0,1);if(_writing)return;_writing=true;}
        _=Task.Run(()=>
        {
            while(true)
            {
                double next;lock(_sync){if(_closed||_pending is null){_writing=false;return;}next=_pending.Value;_pending=null;}
                object? locator=null,connection=null,rows=null;
                try
                {
                    locator=Activator.CreateInstance(Type.GetTypeFromProgID("WbemScripting.SWbemLocator")!);connection=((dynamic)locator!).ConnectServer(".","root\\WMI");rows=((dynamic)connection).ExecQuery("SELECT * FROM WmiMonitorBrightnessMethods");
                    foreach(var row in (System.Collections.IEnumerable)rows){try{if((string)((dynamic)row).InstanceName==_instance)((dynamic)row).WmiSetBrightness(0,(byte)Math.Round(next*100));}finally{Release(row);}}
                    Value=next;
                }
                catch{lock(_sync){Supported=false;_pending=null;_writing=false;}return;}
                finally{Release(rows);Release(connection);Release(locator);}
            }
        });
    }
    private static void Release(object? value){if(value is not null&&Marshal.IsComObject(value))Marshal.FinalReleaseComObject(value);}
    public void Dispose(){lock(_sync){_closed=true;_pending=null;}}
}
