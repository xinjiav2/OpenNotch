using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Windows.Input;
using System.Windows.Threading;
using OpenNotch.Services;
namespace OpenNotch.ViewModels;
public sealed record ShelfItem(string Path) { public string Name=>System.IO.Path.GetFileName(Path); }
public sealed class Reminder : INotifyPropertyChanged
{
    public string Title {get;set;}="";
    private bool _done;
    public bool Done {get=>_done;set{if(_done==value)return;_done=value;PropertyChanged?.Invoke(this,new(nameof(Done)));}}
    public event PropertyChangedEventHandler? PropertyChanged;
}
internal sealed class ActionCommand(Action<object?> run) : ICommand
{
    public event EventHandler? CanExecuteChanged { add{} remove{} }
    public bool CanExecute(object? p)=>true;
    public void Execute(object? p)=>run(p);
}
internal sealed class IslandModel : INotifyPropertyChanged,IAsyncDisposable
{
    private readonly Dispatcher _ui;
    private readonly MediaSession _media;
    private readonly ClipboardHistory _clipboard;
    private readonly PhoneTransfer _phone=new();
    private readonly AudioDevices _audio=new();
    private readonly SystemProbe _probe=new();
    private readonly Stopwatch _progress=new();
    private readonly Stopwatch _mic=new();
    private readonly Stopwatch _countdown=new();
    private Track? _track;
    private TimeSpan _countdownLength;
    private bool _initialBattery=true,_sampling,_closed,_sharing;
    private int? _lastBrightness,_lastBattery;
    private bool _lastAc;
    private string _clock="",_system="",_micText="",_timer="",_telemetry="",_status="",_search="",_link="";
    private BitmapSource? _qr;
    private readonly bool _smoke;
    internal Preferences Settings {get;}
    internal IslandModel(Dispatcher ui,bool smoke)
    {
        _ui=ui; _smoke=smoke;
        Settings=smoke?new():LocalData.Load("settings.json",new Preferences()); Settings.Normalize();
        if(smoke) {Settings.SaveClipboard=false;Settings.CaptureClipboard=false;}
        _clipboard=new(Settings); _media=new(ui);
        _media.Changed+=SetTrack;
        _audio.VolumeChanged+=(v,m)=>_ui.BeginInvoke(new Action(()=>Hud?.Invoke(m?"Volume muted":$"Volume  {v}%",v)));
        _audio.DevicesChanged+=()=>_ui.BeginInvoke(new Action(()=>{if(!_closed) Guard(_audio.Refresh); }));
        _phone.Expired+=()=>_ui.BeginInvoke(new Action(()=>{Link="";Qr=null;Status="Phone transfer expired.";}));
        Reminders=new(smoke?[]:LocalData.Load<List<Reminder>>("reminders.json",[]));
        foreach(var item in Reminders) item.PropertyChanged+=ReminderChanged;
        RefreshClips();
        MediaCommand=new ActionCommand(p=>_=GuardAsync(async()=>{if(!await _media.CommandAsync((string)p!))Status="The player does not support that command.";}));
        CopyClipCommand=new ActionCommand(p=>{if(p is Clip c) Guard(()=>{_clipboard.Restore(c);Status="Copied to clipboard.";});});
        PinClipCommand=new ActionCommand(p=>{if(p is Clip c) Guard(()=>{_clipboard.Pin(c);RefreshClips();});});
        DeleteClipCommand=new ActionCommand(p=>{if(p is Clip c) Guard(()=>{_clipboard.Remove(c);RefreshClips();});});
        RemoveFileCommand=new ActionCommand(p=>{if(p is ShelfItem f) _=RemoveFileAsync(f);});
        LaunchCommand=new ActionCommand(p=>{if(int.TryParse(p?.ToString(),out int i)) Launch(i-1);});
        QuickCommand=new ActionCommand(p=>_=GuardAsync(async()=>Status=await QuickControls.ToggleAsync((string)p!)));
        DeleteReminderCommand=new ActionCommand(p=>{if(p is Reminder r) Guard(()=>{r.PropertyChanged-=ReminderChanged; Reminders.Remove(r);SaveReminders();});});
        StopTimerCommand=new ActionCommand(_=>{_countdown.Reset();Timer="";});
        SendCommand=new ActionCommand(_=>_=StartShareAsync());
        StopShareCommand=new ActionCommand(_=>_=GuardAsync(StopShareAsync));
    }
    private void SetTrack(Track? track)
    {
        _track=track;_progress.Restart();
        Changed(nameof(Title),nameof(Artist),nameof(Art),nameof(Playing),nameof(PlayLabel),nameof(Duration),nameof(CanSeek),nameof(HasMedia));
        TrackChanged?.Invoke();
    }
    internal void SetDesignSample(BitmapSource art)
    {
        if(!_smoke)return;
        SetTrack(new("Evening Current","Paper Seasons",art,false,true,73,216));
        Clock="18:42";
    }
    public event PropertyChangedEventHandler? PropertyChanged;
    internal event Action<string,int?>? Hud;
    internal event Action? TrackChanged;
    private void Changed(params string[] names){foreach(var n in names)PropertyChanged?.Invoke(this,new(n));}
    private void Set<T>(ref T field,T value,[CallerMemberName]string n=""){if(EqualityComparer<T>.Default.Equals(field,value))return;field=value;Changed(n);}
    public string Title=>_track?.Title??"No media playing";
    public string Artist=>_track?.Artist??"Open a media app to get started";
    public BitmapSource? Art=>_track?.Art;
    public bool Playing=>_track?.Playing==true;
    public bool HasMedia=>_track is not null;
    public string PlayLabel=>Playing?"Pause":"Play";
    public double Duration=>_track?.Duration??0;
    public bool CanSeek=>_track?.Seekable==true;
    public double Position=>_track is { } t?Math.Clamp(t.Position+(t.Playing?_progress.Elapsed.TotalSeconds:0),0,t.Duration):0;
    public ObservableCollection<Clip> Clips {get;}=[];
    public ObservableCollection<ShelfItem> Files {get;}=[];
    public ObservableCollection<Reminder> Reminders {get;}
    public string Search {get=>_search;set{Set(ref _search,value);RefreshClips();}}
    public string Status {get=>_status;internal set=>Set(ref _status,value);}
    public string Clock {get=>_clock;private set=>Set(ref _clock,value);}
    public string SystemText {get=>_system;private set=>Set(ref _system,value);}
    public string Mic {get=>_micText;private set=>Set(ref _micText,value);}
    public string Timer {get=>_timer;private set=>Set(ref _timer,value);}
    public string Telemetry {get=>_telemetry;private set=>Set(ref _telemetry,value);}
    public string Link {get=>_link;private set=>Set(ref _link,value);}
    public BitmapSource? Qr {get=>_qr;private set=>Set(ref _qr,value);}
    public ICommand MediaCommand {get;}
    public ICommand CopyClipCommand {get;}
    public ICommand PinClipCommand {get;}
    public ICommand DeleteClipCommand {get;}
    public ICommand RemoveFileCommand {get;}
    public ICommand LaunchCommand {get;}
    public ICommand QuickCommand {get;}
    public ICommand DeleteReminderCommand {get;}
    public ICommand StopTimerCommand {get;}
    public ICommand SendCommand {get;}
    public ICommand StopShareCommand {get;}
    internal async Task StartAsync()
    {
        Guard(_audio.Start);
        await GuardAsync(_media.StartAsync);
    }
    internal void Guard(Action action){try{action();}catch(Exception e){Status=e.Message;}}
    internal async Task GuardAsync(Func<Task> action){try{await action();}catch(Exception e){Status=e.Message;}}
    internal void RefreshClips(){Clips.Clear();foreach(var c in _clipboard.Search(Search))Clips.Add(c);}
    internal void ClearClips()=>Guard(()=>{_clipboard.Clear();RefreshClips();});
    internal void ClipboardSettingsChanged()=>Guard(_clipboard.Persist);
    internal async Task CaptureClipboardAsync()
    {
        if(_closed || !Settings.CaptureClipboard) return;
        for(int i=0;i<4;i++)
        {
            try { if(_clipboard.Capture()) RefreshClips(); return; }
            catch(System.Runtime.InteropServices.ExternalException) when(i<3){await Task.Delay(35); if(_closed)return;}
            catch(Exception e){Status=e.Message;return;}
        }
    }
    internal float AudioPeak()=>_audio.Peak;
    internal Task SeekAsync(double value)=>GuardAsync(async()=>{if(!await _media.CommandAsync("seek",value)) Status="The player did not accept seeking.";});
    internal void AddFiles(IEnumerable<string> paths)
    {
        foreach(var path in paths)
        {
            if(Files.Count==12) break;
            if(File.Exists(path) && !Files.Any(f=>f.Path.Equals(path,StringComparison.OrdinalIgnoreCase))) Files.Add(new(path));
        }
        Status=$"{Files.Count}/12 files on shelf.";
    }
    private async Task RemoveFileAsync(ShelfItem item)
    {
        Files.Remove(item);
        if(_sharing || Qr is not null) await GuardAsync(StopShareAsync);
    }
    private async Task StartShareAsync()
    {
        if(_sharing)return; _sharing=true;
        Link="";Qr=null;
        try { await GuardAsync(async()=>{var result=await _phone.StartAsync(Files.Select(f=>f.Path)); Link=result.Link;Qr=result.Qr;Status="Shared for 10 minutes. Scan only on a trusted network.";}); }
        finally { _sharing=false; }
    }
    private async Task StopShareAsync(){await _phone.StopAsync();Link="";Qr=null;Status="Phone transfer stopped.";}
    internal void ToggleMic()=>Guard(()=>{var result=_audio.ToggleMicrophones(); string status=result.Count==0?"No recording device changed":result.Muted?"Microphones muted":"Microphones unmuted"; if(result.Failures>0)status+=$" ({result.Failures} failed)"; Status=status;Hud?.Invoke(status,null);});
    internal void Launch(int i)=>Guard(()=>
    {
        var path=Settings.Shortcuts[i]?.Trim();
        if(string.IsNullOrWhiteSpace(path)){Status=$"Set shortcut {i+1} in Settings.";Hud?.Invoke(Status,null);return;}
        if(!Path.IsPathFullyQualified(path)||!File.Exists(path))throw new InvalidOperationException($"Shortcut {i+1} needs an existing absolute file path.");
        QuickControls.Open(path);
    });
    internal void AddReminder(string value)=>Guard(()=>{var title=value.Trim();if(title.Length==0||Reminders.Count>=100)return;var r=new Reminder{Title=title};r.PropertyChanged+=ReminderChanged;Reminders.Add(r);SaveReminders();});
    private void ReminderChanged(object? s,PropertyChangedEventArgs e)=>Guard(SaveReminders);
    private void SaveReminders(){if(!_smoke)LocalData.Save("reminders.json",Reminders);}
    internal void StartTimer(string value)
    {
        if(!int.TryParse(value,out int n)||n<1||n>1440){Status="Enter a countdown of 1–1440 minutes.";return;}
        _countdownLength=TimeSpan.FromMinutes(n); _countdown.Restart(); TickDisplay();
    }
    internal void UpdateBrightness(int value)
    {
        if(_lastBrightness.HasValue&&_lastBrightness!=value) Hud?.Invoke($"Brightness  {value}%",value);
        _lastBrightness=value; UpdateSystemText();
    }
    private void UpdateSystemText()=>SystemText=$"Battery: {(_lastBattery.HasValue?$"{_lastBattery}%{(_lastAc?" · plugged in":"")}":"unavailable")}    Brightness: {(_lastBrightness.HasValue?$"{_lastBrightness}%":"unavailable")}";
    private void TickDisplay()
    {
        Clock=DateTime.Now.ToString(Settings.Clock24?"HH:mm":"h:mm tt");
        Mic=_mic.IsRunning?$"Mic live  {_mic.Elapsed:hh\\:mm\\:ss}":"";
        if(!_countdown.IsRunning)return;
        var left=_countdownLength-_countdown.Elapsed;
        if(left<=TimeSpan.Zero){_countdown.Reset();Timer="";Hud?.Invoke("Focus timer finished",null);return;}
        Timer=$"Focus  {left:hh\\:mm\\:ss}";
    }
    internal async Task TickAsync(bool telemetry)
    {
        TickDisplay();
        if(_sampling||_closed)return;
        _sampling=true; string? csv=Settings.PresentMonCsv;
        try
        {
            var d=await Task.Run(()=>_probe.Read(telemetry,csv)); if(_closed)return;
            Telemetry=d.Telemetry;
            if(d.Mic&&!_mic.IsRunning)_mic.Start(); else if(!d.Mic&&_mic.IsRunning)_mic.Reset();
            if(d.Battery is int bat && !_initialBattery && (d.OnAc!=_lastAc || bat<=20&&_lastBattery>20 || bat<=10&&_lastBattery>10)) Hud?.Invoke(d.OnAc?$"Charging  {bat}%":$"Battery  {bat}%",bat);
            _lastBattery=d.Battery;_lastAc=d.OnAc;_initialBattery=false;
            UpdateSystemText();
        }
        catch(Exception e){Status=e.Message;}
        finally {_sampling=false;if(_closed)_probe.Dispose();}
    }
    public async ValueTask DisposeAsync(){_closed=true;_media.Dispose();_audio.Dispose();if(!_sampling)_probe.Dispose();await _phone.DisposeAsync();}
}