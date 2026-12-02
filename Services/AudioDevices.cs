using NAudio.CoreAudioApi;
using NAudio.CoreAudioApi.Interfaces;
namespace OpenNotch.Services;
internal sealed class AudioDevices : IMMNotificationClient, IDisposable
{
    private MMDeviceEnumerator? _enumerator;
    private MMDevice? _output;
    private AudioEndpointVolume? _volume;
    internal event Action<int,bool>? VolumeChanged;
    internal event Action? DevicesChanged;
    internal void Start()
    {
        _enumerator=new MMDeviceEnumerator(); _enumerator.RegisterEndpointNotificationCallback(this); Refresh();
    }
    internal void Refresh()
    {
        ClearOutput();
        try
        {
            _output=_enumerator?.GetDefaultAudioEndpoint(DataFlow.Render,Role.Multimedia);
            _volume=_output?.AudioEndpointVolume;
            if(_volume is not null) _volume.OnVolumeNotification+=NotifyVolume;
        }
        catch(System.Runtime.InteropServices.COMException) { }
    }
    internal float Peak => _output?.AudioMeterInformation.MasterPeakValue ?? 0;
    private void NotifyVolume(AudioVolumeNotificationData notification) => VolumeChanged?.Invoke((int)Math.Round(notification.MasterVolume*100),notification.Muted);
    internal (int Count,int Failures,bool Muted) ToggleMicrophones()
    {
        if(_enumerator is null) return (0,0,false);
        var devices=_enumerator.EnumerateAudioEndPoints(DataFlow.Capture,DeviceState.Active).ToArray();
        var volumes=new List<AudioEndpointVolume>(); int failures=0;
        try
        {
            bool mute=false;
            foreach(var d in devices)
            {
                try { var v=d.AudioEndpointVolume; if(!v.Mute) mute=true; volumes.Add(v); }
                catch(System.Runtime.InteropServices.COMException) { failures++; }
            }
            foreach(var v in volumes) try { v.Mute=mute; } catch(System.Runtime.InteropServices.COMException) { failures++; }
            return (devices.Length-failures,failures,mute);
        }
        finally { foreach(var d in devices) d.Dispose(); }
    }
    public void OnDeviceStateChanged(string id,DeviceState state) => DevicesChanged?.Invoke();
    public void OnDeviceAdded(string id) => DevicesChanged?.Invoke();
    public void OnDeviceRemoved(string id) => DevicesChanged?.Invoke();
    public void OnDefaultDeviceChanged(DataFlow flow,Role role,string id) { if(flow==DataFlow.Render && role==Role.Multimedia) DevicesChanged?.Invoke(); }
    public void OnPropertyValueChanged(string id,PropertyKey key) { }
    private void ClearOutput()
    {
        if(_volume is not null) _volume.OnVolumeNotification-=NotifyVolume;
        _volume=null; _output?.Dispose(); _output=null;
    }
    public void Dispose()
    {
        ClearOutput();
        _enumerator?.UnregisterEndpointNotificationCallback(this); _enumerator?.Dispose(); _enumerator=null;
    }
}