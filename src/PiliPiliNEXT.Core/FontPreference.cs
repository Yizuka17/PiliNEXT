namespace PiliPiliNEXT.Core;
public sealed record FontPreference(string Family,int Weight,double Scale)
{
    public static FontPreference From(BackupDocument backup)
    {
        var family=backup.Text("appFont").Trim();
        if(family.Length>200||family.Any(char.IsControl)||family.Contains('/')||family.Contains('\\')||family.Contains('#')||family.Contains(':'))family="";
        var w=backup.Number("appFontWeightV2",3);var s=backup.Number("defaultTextScale",1);
        return new(family,double.IsFinite(w)?(int)Math.Clamp(w,0,8):3,double.IsFinite(s)?Math.Clamp(s,.85,1.6):1);
    }
    public void Save(BackupDocument backup)
    {
        if(Family.Length==0)backup.Settings.Remove("appFont");else backup.Set("appFont",Family);
        backup.Set("appFontWeightV2",Weight);backup.Set("defaultTextScale",Scale);
    }
    public ushort NativeWeight=>(ushort)((Weight+1)*100);
}
