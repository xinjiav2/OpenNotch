using Windows.Media.Control;
using System.Windows.Threading;
using Playback=Windows.Media.Control.GlobalSystemMediaTransportControlsSessionPlaybackStatus;
namespace OpenNotch.Services;
internal sealed record Track(string Title,string Artist,BitmapSource? Art,bool Playing,bool Seekable,double Position,double Duration);
internal sealed class MediaSession(Dispatcher dispatcher) : IDisposable
{
    private GlobalSystemMediaTransportControlsSessionManager? _manager;
    private GlobalSystemMediaTransportControlsSession? _current;
    private bool _closed;
    private int _revision;
    internal event Action<Track?>? Changed;
    internal async Task StartAsync()
    {
        var manager=await GlobalSystemMediaTransportControlsSessionManager.RequestAsync();
        if(_closed) return;
        _manager=manager; manager.CurrentSessionChanged+=ManagerChanged; manager.SessionsChanged+=SessionsChanged;
        await AttachAsync();
    }
    private void ManagerChanged(GlobalSystemMediaTransportControlsSessionManager s,CurrentSessionChangedEventArgs e) => Queue(AttachAsync);
    private void SessionsChanged(GlobalSystemMediaTransportControlsSessionManager s,SessionsChangedEventArgs e) => Queue(AttachAsync);
    private void PropertiesChanged(GlobalSystemMediaTransportControlsSession s,MediaPropertiesChangedEventArgs e) => Queue(RefreshAsync);
    private void PlaybackChanged(GlobalSystemMediaTransportControlsSession s,PlaybackInfoChangedEventArgs e) => Queue(RefreshAsync);
    private void TimelineChanged(GlobalSystemMediaTransportControlsSession s,TimelinePropertiesChangedEventArgs e) => Queue(RefreshAsync);
    private void Queue(Func<Task> action) => dispatcher.BeginInvoke(new Action(async ()=>{ if(!_closed) try { await action(); } catch { } }));
    private void Detach()
    {
        if(_current is null) return;
        _current.MediaPropertiesChanged-=PropertiesChanged; _current.PlaybackInfoChanged-=PlaybackChanged; _current.TimelinePropertiesChanged-=TimelineChanged;
    }
    private async Task AttachAsync()
    {
        var s=_manager?.GetCurrentSession();
        if(s!=_current)
        {
            Detach(); _current=s;
            if(s is not null) { s.MediaPropertiesChanged+=PropertiesChanged; s.PlaybackInfoChanged+=PlaybackChanged; s.TimelinePropertiesChanged+=TimelineChanged; }
        }
        await RefreshAsync();
    }
    private async Task RefreshAsync()
    {
        var rev=++_revision; var s=_current;
        if(s is null) { Changed?.Invoke(null); return; }
        var props=await s.TryGetMediaPropertiesAsync(); BitmapSource? art=null;
        if(props.Thumbnail is not null)
        {
            try
            {
                using var file=await props.Thumbnail.OpenReadAsync();
                if(file.Size<=8*1024*1024) art=Images.Decode(file.AsStreamForRead(),160);
            }
            catch { }
        }
        if(rev!=_revision || _closed) return;
        var state=s.GetPlaybackInfo(); var tl=s.GetTimelineProperties();
        var position=(tl.Position-tl.StartTime).TotalSeconds;
        if(state.PlaybackStatus==Playback.Playing && tl.LastUpdatedTime!=DateTimeOffset.MinValue)
            position+=Math.Clamp((DateTimeOffset.UtcNow-tl.LastUpdatedTime).TotalSeconds,0,30)*(state.PlaybackRate??1);
        double duration=Math.Max(0,(tl.EndTime-tl.StartTime).TotalSeconds);
        Changed?.Invoke(new(props.Title,props.Artist,art,state.PlaybackStatus==Playback.Playing,state.Controls.IsPlaybackPositionEnabled && duration>0,Math.Clamp(position,0,duration),duration));
    }
    internal async Task<bool> CommandAsync(string command,double seconds=0)
    {
        var s=_current;
        if(s is null) return false;
        return command switch
        {
            "previous"=>await s.TrySkipPreviousAsync(),"next"=>await s.TrySkipNextAsync(),"play"=>await s.TryTogglePlayPauseAsync(),
            "seek"=>await s.TryChangePlaybackPositionAsync((s.GetTimelineProperties().StartTime+TimeSpan.FromSeconds(seconds)).Ticks),_=>false
        };
    }
    public void Dispose()
    {
        _closed=true; Detach();
        if(_manager is not null) { _manager.CurrentSessionChanged-=ManagerChanged; _manager.SessionsChanged-=SessionsChanged; }
    }
}