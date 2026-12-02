using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using Microsoft.Win32;
using LibreHardwareMonitor.Hardware;
using Windows.Devices.Radios;
namespace OpenNotch.Services;
internal sealed class SystemProbe : IDisposable
{
    private Computer? _gpu; private bool _gpuTried;
    private ulong _prevIdle,_prevTotal;
    private int _tick;
    private bool _mic;
    private double? _gpuLoad;
    internal readonly record struct Sample(int? Battery,bool OnAc,bool Mic,string Telemetry);
    [DllImport("kernel32.dll")] private static extern bool GetSystemTimes(out ulong idle,out ulong kernel,out ulong user);
    [DllImport("kernel32.dll")] private static extern bool GlobalMemoryStatusEx(ref Mem data);
    [StructLayout(LayoutKind.Sequential)] private struct Mem { public uint Length,Load; public ulong Total,Free,Page,PageFree,Virtual,VirtualFree,Extended; }
    internal Sample Read(bool telemetry,string? csv)
    {
        _tick++;
        if(_tick%3==1) _mic=HasMicrophoneUse();
        var power=System.Windows.Forms.SystemInformation.PowerStatus;
        int? battery=(power.BatteryChargeStatus.HasFlag(System.Windows.Forms.BatteryChargeStatus.NoSystemBattery) || power.BatteryChargeStatus==System.Windows.Forms.BatteryChargeStatus.Unknown) ? null : (int)Math.Round(power.BatteryLifePercent*100);
        if(!telemetry && _gpuTried) { CloseGpu(); _gpuTried=false; }
        return new(battery,power.PowerLineStatus==System.Windows.Forms.PowerLineStatus.Online,_mic,telemetry?Telemetry(csv):"");
    }
    private static bool HasMicrophoneUse()
    {
        try
        {
            using var root=Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\CapabilityAccessManager\ConsentStore\microphone");
            if(root is null) return false;
            foreach(string name in root.GetSubKeyNames())
            {
                using var app=root.OpenSubKey(name);
                if(app is null) continue;
                if(IsLive(app)) return true;
                if(name=="NonPackaged") foreach(var path in app.GetSubKeyNames())
                {
                    using var exe=app.OpenSubKey(path);
                    if(exe is not null && IsLive(exe)) return true;
                }
            }
        }
        catch(Exception e) when(e is UnauthorizedAccessException or IOException or System.Security.SecurityException) { }
        return false;
        static bool IsLive(RegistryKey k)=>k.GetValue("LastUsedTimeStart") is long start && start>0 && k.GetValue("LastUsedTimeStop") is long end && end==0;
    }
    private string Telemetry(string? csv)
    {
        double? cpu=null;
        if(GetSystemTimes(out ulong idle,out ulong kernel,out ulong user))
        {
            var total=kernel+user;
            if(_prevTotal>0 && total>_prevTotal && idle>=_prevIdle) cpu=Math.Clamp(100.0*(1.0-(idle-_prevIdle)/(double)(total-_prevTotal)),0,100);
            _prevTotal=total; _prevIdle=idle;
        }
        var mem=new Mem{Length=(uint)Marshal.SizeOf<Mem>()};
        var ram=GlobalMemoryStatusEx(ref mem)?$"{(mem.Total-mem.Free)/1073741824.0:N1} GB":"—";
        if(!_gpuTried || _tick%2==0) _gpuLoad=ReadGpu();
        double? fps=ReadFps(csv);
        return $"CPU {Percent(cpu)}  ·  GPU {Percent(_gpuLoad)}  ·  RAM {ram}  ·  {(fps.HasValue ? $"{fps.Value:0} FPS" : "FPS —")}";
        static string Percent(double? value)=>value.HasValue?$"{value.Value:0}%":"—";
    }
    private double? ReadGpu()
    {
        try
        {
            if(!_gpuTried) { _gpuTried=true; _gpu=new Computer { IsGpuEnabled=true }; _gpu.Open(); }
            if(_gpu is null) return null;
            var loads=new List<double>();
            foreach(var gpu in _gpu.Hardware)
            {
                if(gpu.HardwareType is not (HardwareType.GpuAmd or HardwareType.GpuIntel or HardwareType.GpuNvidia)) continue;
                gpu.Update();
                var sensor=gpu.Sensors.FirstOrDefault(s=>s.SensorType==SensorType.Load && (s.Name=="GPU Core"||s.Name=="GPU D3D 3D"));
                if(sensor?.Value is float value) loads.Add(value);
            }
            return loads.Count>0 ? loads.Max() : null;
        }
        catch { CloseGpu(); return null; }
    }
    private static double? ReadFps(string? path)
    {
        if(string.IsNullOrWhiteSpace(path)) return null;
        try
        {
            if(DateTime.UtcNow-File.GetLastWriteTimeUtc(path)>TimeSpan.FromSeconds(5)) return null;
            using var file=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete);
            using var reader=new StreamReader(file);
            var header=reader.ReadLine()?.Split(',')??[];
            int index=Array.FindIndex(header,s=>s.Trim('"').Equals("MsBetweenPresents",StringComparison.OrdinalIgnoreCase));
            if(index<0) index=Array.FindIndex(header,s=>s.Trim('"').Equals("FrameTime",StringComparison.OrdinalIgnoreCase));
            if(index<0) return null;
            if(file.Length>64_000) { reader.DiscardBufferedData(); file.Seek(-64_000,SeekOrigin.End); reader.ReadLine(); }
            var tail=reader.ReadToEnd().Split('\n');
            var samples=tail.SkipLast(1).TakeLast(60).Select(s=>s.TrimEnd('\r').Split(','))
                .Where(c=>c.Length==header.Length&&double.TryParse(c[index].Trim('"'),NumberStyles.Float,CultureInfo.InvariantCulture,out double ms)&&ms>0&&ms<1000)
                .Select(c=>double.Parse(c[index].Trim('"'),CultureInfo.InvariantCulture)).ToArray();
            return samples.Length>0?1000/samples.Average():null;
        }
        catch(Exception e) when(e is IOException or UnauthorizedAccessException or ArgumentException) { return null; }
    }
    private void CloseGpu() { try { _gpu?.Close(); } catch { } _gpu=null; _gpuLoad=null; }
    public void Dispose() => CloseGpu();
}
internal static class QuickControls
{
    internal static async Task<string> ToggleAsync(string action)
    {
        if(action=="dnd") { Open("ms-settings:notifications"); return "Use Do Not Disturb in Windows notification settings."; }
        bool wifi=action=="wifi"; var kind=wifi ? RadioKind.WiFi : RadioKind.Bluetooth;
        string name=wifi?"Wi-Fi":"Bluetooth";
        try
        {
            if(await Radio.RequestAccessAsync()==RadioAccessStatus.Allowed)
            {
                var radios=(await Radio.GetRadiosAsync()).Where(r=>r.Kind==kind&&r.State is RadioState.On or RadioState.Off).ToArray();
                if(radios.Length>0)
                {
                    var state=radios.Any(r=>r.State==RadioState.On)?RadioState.Off:RadioState.On;
                    var results=new List<RadioAccessStatus>();
                    foreach(var radio in radios) results.Add(await radio.SetStateAsync(state));
                    if(results.All(r=>r==RadioAccessStatus.Allowed)) return $"{name} {state.ToString().ToLowerInvariant()}.";
                }
            }
        }
        catch(Exception e) when(e is COMException or UnauthorizedAccessException) { }
        Open(wifi?"ms-settings:network-wifi":"ms-settings:bluetooth"); return $"Windows did not allow directly toggling {name}; settings opened.";
    }
    internal static void Open(string target)=>Process.Start(new ProcessStartInfo(target){ UseShellExecute=true });
}