using System.Runtime.InteropServices;
namespace OpenNotch.Services;
public sealed record Clip(string Id,string? Text,byte[]? Png,bool Pinned)
{
    public string Caption => Text is string t ? t.Replace('\r',' ').Replace('\n',' ')[..Math.Min(t.Length,120)] : "Image thumbnail";
    public BitmapSource? Image => Png is null ? null : Images.Decode(new MemoryStream(Png));
}
internal static class Images
{
    public static BitmapImage Decode(Stream stream,int width=0)
    {
        using(stream)
        {
            var b=new BitmapImage(); b.BeginInit(); b.CacheOption=BitmapCacheOption.OnLoad;
            if(width>0) b.DecodePixelWidth=width;
            b.StreamSource=stream; b.EndInit(); b.Freeze(); return b;
        }
    }
}
internal sealed class ClipboardHistory
{
    private const int Limit=30;
    private readonly Preferences _settings;
    private readonly List<Clip> _items;
    internal ClipboardHistory(Preferences settings)
    {
        _settings=settings;
        _items=settings.SaveClipboard ? LocalData.Load<List<Clip>>("clipboard.json",[]).Take(Limit).ToList() : [];
    }
    internal IEnumerable<Clip> Search(string search) => _items.Where(c=>c.Caption.Contains(search,StringComparison.OrdinalIgnoreCase)||c.Text?.Contains(search,StringComparison.OrdinalIgnoreCase)==true).OrderByDescending(c=>c.Pinned);
    internal bool Capture()
    {
        if(!_settings.CaptureClipboard) return false;
        var data=Clipboard.GetDataObject();
        // Respect Windows/application opt-outs for clipboard history and cloud sync.
        if(data is null || data.GetDataPresent("ExcludeClipboardContentFromMonitorProcessing",false) || DisabledBySource(data)) return false;
        string? text=null; byte[]? png=null;
        if(Clipboard.ContainsText())
        {
            text=Clipboard.GetText();
            if(string.IsNullOrWhiteSpace(text)||text.Length>128_000) return false;
        }
        else if(Clipboard.ContainsImage() && Clipboard.GetImage() is BitmapSource source)
        {
            var scale=Math.Min(1,256.0/Math.Max(source.PixelWidth,source.PixelHeight));
            if(scale<1) source=new TransformedBitmap(source,new ScaleTransform(scale,scale));
            var encoder=new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(source));
            using var stream=new MemoryStream(); encoder.Save(stream); png=stream.ToArray();
        }
        else return false;
        var previous=_items.Find(c=>c.Text==text && (png is null ? c.Png is null : c.Png is not null && png.AsSpan().SequenceEqual(c.Png)));
        if(previous is null && _items.Count==Limit)
        {
            var index=_items.FindLastIndex(c=>!c.Pinned);
            if(index<0) return false;
            _items.RemoveAt(index);
        }
        if(previous is not null) _items.Remove(previous);
        _items.Insert(0,previous??new Clip(Guid.NewGuid().ToString("N"),text,png,false));
        Persist(); return true;
    }
    private static bool DisabledBySource(IDataObject data)
    {
        foreach(string name in new[]{"CanIncludeInClipboardHistory","CanUploadToCloudClipboard"})
            if(data.GetDataPresent(name,false))
            {
                var value=data.GetData(name,false);
                if(value is int i && i==0 || value is MemoryStream s && s.ToArray().Take(4).All(b=>b==0)) return true;
            }
        return false;
    }
    internal void Restore(Clip item)
    {
        if(item.Text is string t) Clipboard.SetText(t);
        else if(item.Image is BitmapSource b) Clipboard.SetImage(b);
    }
    internal void Pin(Clip item)
    {
        int index=_items.FindIndex(c=>c.Id==item.Id);
        if(index>=0) _items[index]=_items[index] with { Pinned=!_items[index].Pinned };
        Persist();
    }
    internal void Remove(Clip item) { _items.RemoveAll(c=>c.Id==item.Id); Persist(); }
    internal void Clear() { _items.Clear(); Persist(); }
    internal void Persist()
    {
        if(_settings.SaveClipboard) LocalData.Save("clipboard.json",_items);
        else LocalData.Delete("clipboard.json");
    }
}