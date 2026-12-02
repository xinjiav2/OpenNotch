using OpenNotch.Views;
namespace OpenNotch;
public partial class App : Application
{
    private Mutex? _instance;
    private bool _owns;
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        ApplyContrast();
        SystemParameters.StaticPropertyChanged+=ContrastChanged;
        bool smoke = e.Args.Contains("--smoke-test");
        _instance = new Mutex(true, @"Local\OpenNotch.Desktop" + (smoke ? ".SmokeTest" : ""), out _owns);
        if (!_owns) { Shutdown(); return; }
        MainWindow = new IslandWindow(smoke, e.Args.Contains("--idle-test"));
        MainWindow.Show();
    }
    private void ContrastChanged(object? sender,System.ComponentModel.PropertyChangedEventArgs e)
    {if(e.PropertyName==nameof(SystemParameters.HighContrast))Dispatcher.InvokeAsync(ApplyContrast);}
    private void ApplyContrast()
    {
        var mapping=new Dictionary<string,Brush>{["Ink"]=SystemColors.WindowTextBrush,["Muted"]=SystemColors.WindowTextBrush,["Accent"]=SystemColors.HighlightBrush,["OnAccent"]=SystemColors.HighlightTextBrush,["Surface"]=SystemColors.WindowBrush,["Raised"]=SystemColors.ControlBrush,["Hover"]=SystemColors.ControlBrush,["Selected"]=SystemColors.ControlBrush,["Stroke"]=SystemColors.WindowTextBrush,["SettingsSurface"]=SystemColors.WindowBrush};
        foreach(var (key,brush) in mapping)if(SystemParameters.HighContrast)Resources[key]=brush;else Resources.Remove(key);
    }
    protected override void OnExit(ExitEventArgs e)
    {
        SystemParameters.StaticPropertyChanged-=ContrastChanged;
        if (_owns) _instance?.ReleaseMutex();
        _instance?.Dispose();
        base.OnExit(e);
    }
}