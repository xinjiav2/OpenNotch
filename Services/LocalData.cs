using System.Text.Json;
using Microsoft.Win32;
namespace OpenNotch.Services;
public enum IslandTheme { Oled, Graphite, Acrylic }
public enum IslandShape { Notch, Floating }
public sealed class Preferences
{
    public IslandTheme Theme { get; set; } = IslandTheme.Oled;
    public IslandShape Shape { get; set; }
    public int HoverDelay { get; set; } = 150;
    public string? Monitor { get; set; }
    public bool Clock24 { get; set; } = true;
    public bool SaveClipboard { get; set; } = true;
    public bool CaptureClipboard { get; set; } = true;
    public bool GameStrip { get; set; }
    public string? PresentMonCsv { get; set; }
    public string?[] Shortcuts { get; set; } = new string?[6];
    public void Normalize()
    {
        HoverDelay=Math.Clamp(HoverDelay,0,2000);
        Shortcuts=(Shortcuts??[]).Concat(new string?[6]).Take(6).ToArray();
    }
}
internal static class LocalData
{
    internal static string Root { get; }=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"OpenNotch");
    public static T Load<T>(string name,T fallback)
    {
        try { return JsonSerializer.Deserialize<T>(File.ReadAllText(Path.Combine(Root,name))) ?? fallback; }
        catch(Exception e) when(e is IOException or UnauthorizedAccessException or JsonException) { return fallback; }
    }
    public static void Save<T>(string name,T data)
    {
        Directory.CreateDirectory(Root);
        string path=Path.Combine(Root,name), temp=path+".tmp";
        File.WriteAllText(temp,JsonSerializer.Serialize(data));
        File.Move(temp,path,true);
    }
    public static void Delete(string name) => File.Delete(Path.Combine(Root,name));
    public static bool Startup
    {
        get { using var key=Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run"); return key?.GetValue("OpenNotch") is string; }
        set
        {
            using var key=Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run");
            if(value)
            {
                var exe=Environment.ProcessPath??throw new InvalidOperationException("Cannot locate OpenNotch.exe.");
                if(!string.Equals(Path.GetFileNameWithoutExtension(exe),"OpenNotch",StringComparison.OrdinalIgnoreCase)) throw new InvalidOperationException("Run OpenNotch.exe before enabling startup.");
                key.SetValue("OpenNotch",$"\"{exe}\"");
            }
            else key.DeleteValue("OpenNotch",false);
        }
    }
}