using System.Net;
using System.Net.Http;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using Microsoft.Win32;
using OpenNotch.Interop;
using OpenNotch.Services;
using OpenNotch.ViewModels;
using Forms=System.Windows.Forms;
namespace OpenNotch.Views;
public partial class IslandWindow : Window
{
    private const double ExpandedWidth=484, ExpandedHeight=336, CompactHeight=46;
    private readonly IslandModel _model;
    private readonly bool _smoke,_idleTest;
    private readonly DispatcherTimer _hover=new(),_leave=new(),_tick=new(),_hudTimer=new(),_seekTimer=new(),_barsTimer=new(),_resizeTimer=new();
    private readonly List<int> _hotkeys=[];
    private HwndSource? _source;
    private Forms.NotifyIcon? _tray;
    private SettingsWindow? _settings;
    private nint _hwnd,_priorForeground,_brightnessRegistration;
    private bool _expanded,_seek,_editing,_closing,_clipboardListening,_placing;
    private long _resizeStart;
    private double _fromW,_fromH,_toW,_toH;
    private readonly KeySpline _easing=new(.18,.78,.22,1);
    private Point _dragStart;
    private ShelfItem? _dragItem;
    public IslandWindow(bool smoke,bool idleTest=false)
    {
        _smoke=smoke;_idleTest=idleTest;
        _model=new(Dispatcher,smoke||idleTest);
        InitializeComponent(); DataContext=_model;
        _model.Hud+=ShowHud; _model.TrackChanged+=UpdateBars;
        _hover.Tick+=(_,_)=>{_hover.Stop();if(IsMouseOver) SetExpanded(true);};
        _leave.Interval=TimeSpan.FromMilliseconds(210);
        _leave.Tick+=(_,_)=>
        {
            if(_settings is not null || PointerInside()){_leave.Stop();return;}
            if(_seek && Mouse.LeftButton==MouseButtonState.Pressed)return;
            _leave.Stop();SetExpanded(false);
        };
        _tick.Interval=TimeSpan.FromSeconds(1); _tick.Tick+=async (_,_)=>await RefreshAsync();
        _seekTimer.Interval=TimeSpan.FromMilliseconds(250); _seekTimer.Tick+=(_,_)=>{UpdateScrub();if(!_smoke&&!PointerInside()&&!_leave.IsEnabled)_leave.Start();};
        _resizeTimer.Interval=TimeSpan.FromMilliseconds(16);_resizeTimer.Tick+=(_,_)=>ResizeFrame();
        _hudTimer.Interval=TimeSpan.FromSeconds(2.2); _hudTimer.Tick+=(_,_)=>{_hudTimer.Stop();Hud.Visibility=Visibility.Collapsed;UpdateCompact();UpdateBars();};
        _barsTimer.Interval=TimeSpan.FromMilliseconds(85);_barsTimer.Tick+=(_,_)=>PulseBars();
        Loaded+=Ready; Closing+=ClosingWindow;
        Compact.AllowDrop=true;
        Compact.DragEnter+=(_,e)=>{if(e.Data.GetDataPresent(DataFormats.FileDrop)){Tabs.SelectedIndex=2;SetExpanded(true);e.Effects=DragDropEffects.Copy;e.Handled=true;}};
        Compact.DragOver+=ShelfDragOver; Compact.Drop+=ShelfDrop;
    }
    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        _hwnd=new WindowInteropHelper(this).Handle; _source=HwndSource.FromHwnd(_hwnd); _source.AddHook(Messages);
        Native.SetPassive(_hwnd,true);
        if(!_smoke)_brightnessRegistration=Native.ListenBrightness(_hwnd);
        if(!_smoke&&!_idleTest)
        {
            _clipboardListening=Native.AddClipboardFormatListener(_hwnd);
            if(!_clipboardListening)_model.Status="Windows did not register the clipboard listener.";
            Register(1,0x4D); for(int i=0;i<6;i++)Register(10+i,(uint)(0x31+i));
            SystemEvents.DisplaySettingsChanged+=DisplayChanged;
        }
        ApplyPreferences();
    }
    private void Register(int id,uint key)
    {
        if(Native.RegisterHotKey(_hwnd,id,0x4003,key))_hotkeys.Add(id);
        else _model.Status="One or more hotkeys are already in use or unavailable.";
    }
    private nint Messages(nint hwnd,int message,nint wParam,nint lParam,ref bool handled)
    {
        if(Native.ReadBrightnessMessage(message,wParam,lParam) is int brightness)Dispatcher.BeginInvoke(new Action(()=>_model.UpdateBrightness(brightness)));
        if(message==Native.MouseActivate&&!_editing){handled=true;return 3;}
        if(message==Native.ClipboardUpdate){Dispatcher.BeginInvoke(new Action(()=>_=_model.CaptureClipboardAsync()));}
        if(message==Native.Hotkey)
        {
            int id=wParam.ToInt32();
            if(id==1)_model.ToggleMic();else if(id>=10&&id<=15)_model.Launch(id-10);
            handled=true;
        }
        return 0;
    }
    private async void Ready(object sender,RoutedEventArgs e)
    {
        if(_smoke){await SmokeAsync();return;}
        CreateTray(); _tick.Start(); _=RefreshAsync(); await _model.StartAsync();
    }
    private void CreateTray()
    {
        var menu=new Forms.ContextMenuStrip();
        menu.Items.Add("Show / hide",null,(_,_)=>ToggleVisibility());
        menu.Items.Add("Settings",null,(_,_)=>ShowSettings());
        menu.Items.Add("Pause clipboard capture",null,(_,_)=>{_model.Settings.CaptureClipboard=!_model.Settings.CaptureClipboard;PersistSettings();});
        menu.Opening+=(_,_)=>menu.Items[2].Text=_model.Settings.CaptureClipboard?"Pause clipboard capture":"Resume clipboard capture";
        menu.Items.Add("Clear clipboard history…",null,(_,_)=>
        {if(MessageBox.Show("Remove all saved clipboard items, including pins?","OpenNotch",MessageBoxButton.YesNo,MessageBoxImage.Question)==MessageBoxResult.Yes)_model.ClearClips();});
        menu.Items.Add("Exit",null,(_,_)=>Close());
        _tray=new Forms.NotifyIcon{Icon=System.Drawing.SystemIcons.Application,Text="OpenNotch",ContextMenuStrip=menu,Visible=true};
        _tray.DoubleClick+=(_,_)=>ToggleVisibility();
    }
    private void ToggleVisibility(){if(IsVisible){SetExpanded(false,false);Hide();}else{Show();Place();}UpdateBars();}
    private void DisplayChanged(object? s,EventArgs e)=>Dispatcher.BeginInvoke(new Action(Place));
    private void LayoutChanged(object s,SizeChangedEventArgs e)=>Place();
    private void DpiChangedHandler(object s,DpiChangedEventArgs e)=>Dispatcher.BeginInvoke(new Action(Place));
    private void Place()
    {
        if(_hwnd==0||_placing)return;
        var screen=Forms.Screen.AllScreens.FirstOrDefault(s=>s.DeviceName==_model.Settings.Monitor)??Forms.Screen.PrimaryScreen;
        if(screen is null)return;
        _placing=true;
        try { Native.Place(_hwnd,screen.Bounds,Width,Height,_model.Settings.Shape==IslandShape.Floating); }
        finally { _placing=false; }
    }
    private void EnterIsland(object s,MouseEventArgs e)
    {
        _leave.Stop(); if(_expanded)return;
        if(_model.Settings.HoverDelay==0){SetExpanded(true);return;}
        _hover.Interval=TimeSpan.FromMilliseconds(_model.Settings.HoverDelay); _hover.Start();
    }
    private bool PointerInside()=>_hwnd!=0 && Native.CursorInside(_hwnd);
    private void LeaveIsland(object s,MouseEventArgs e){_hover.Stop();if(_expanded)_leave.Start();}
    private double CompactWidth=>_model.Settings.GameStrip?382:248;
    private void SetExpanded(bool expanded,bool animate=true)
    {
        if(expanded==_expanded && animate)return;
        _expanded=expanded; _hover.Stop();_leave.Stop();
        if(!expanded){Expanded.Visibility=Visibility.Collapsed;_seek=false;ReleaseText(true);}
        Compact.Visibility=expanded?Visibility.Collapsed:Visibility.Visible;
        if(expanded)_seekTimer.Start();else _seekTimer.Stop();
        UpdateBars(); UpdateScrub();
        ResizeTo(expanded?ExpandedWidth:CompactWidth,expanded?ExpandedHeight:CompactHeight,animate);
    }
    private void ResizeTo(double width,double height,bool animate)
    {
        _resizeTimer.Stop();
        _fromW=Width;_fromH=Height;_toW=width;_toH=height;
        if(!animate || (!_smoke&&!SystemParameters.ClientAreaAnimation)){FinishResize();return;}
        _resizeStart=System.Diagnostics.Stopwatch.GetTimestamp();
        _resizeTimer.Start();
    }
    private void ResizeFrame()
    {
        double progress=System.Diagnostics.Stopwatch.GetElapsedTime(_resizeStart).TotalMilliseconds/235;
        if(progress>=1){FinishResize();return;}
        double eased=_easing.GetSplineProgress(progress);
        ApplySize(_fromW+(_toW-_fromW)*eased,_fromH+(_toH-_fromH)*eased);
    }
    private void FinishResize()
    {
        _resizeTimer.Stop();
        ApplySize(_toW,_toH);
        Expanded.Visibility=_expanded?Visibility.Visible:Visibility.Collapsed;
    }
    private void ApplySize(double width,double height)
    {
        // Use ordinary WPF property values, then commit the same dimensions to the HWND.
        // An animated Window.Height can finish in WPF while the HWND still has stale bounds.
        _placing=true;
        try { Width=width;Height=height; }
        finally { _placing=false; }
        Place();
    }
    private void UpdateBars()
    {
        if(_model.Playing&&!_expanded&&IsVisible&&SystemParameters.ClientAreaAnimation&&Hud.Visibility!=Visibility.Visible)
        { if(!_barsTimer.IsEnabled)_barsTimer.Start(); }
        else _barsTimer.Stop();
    }
    private void PulseBars()
    {
        float peak;
        try { peak=_model.AudioPeak(); }
        catch(System.Runtime.InteropServices.COMException) { peak=0; }
        double power=Math.Sqrt(Math.Clamp(peak,0,1));
        Bar1.Height=4+power*9; Bar2.Height=4+power*16; Bar3.Height=4+power*12; Bar4.Height=4+power*7;
    }
    private void UpdateCompact()
    {
        bool useHud=Hud.Visibility==Visibility.Visible;
        CompactNormal.Visibility=(!useHud&&!_model.Settings.GameStrip)?Visibility.Visible:Visibility.Collapsed;
        Strip.Visibility=(!useHud&&_model.Settings.GameStrip)?Visibility.Visible:Visibility.Collapsed;
    }
    private void ShowHud(string text,int? level)
    {
        if(!IsVisible)return;
        if(_expanded)_model.Status=text;
        HudText.Text=text;HudLevel.Visibility=level.HasValue?Visibility.Visible:Visibility.Collapsed;HudLevel.Value=level??0;
        Hud.Visibility=Visibility.Visible;UpdateCompact();UpdateBars();_hudTimer.Stop();_hudTimer.Start();
    }
    private async Task RefreshAsync()=>await _model.TickAsync(_model.Settings.GameStrip||_expanded&&Tabs.SelectedItem==SystemTab);
    private void TabChanged(object sender,SelectionChangedEventArgs e){if(IsLoaded && e.Source==Tabs)_=RefreshAsync();}
    private void BeginScrub(object sender,MouseButtonEventArgs e)=>_seek=true;
    private async void EndScrub(object sender,MouseButtonEventArgs e){if(!_seek)return;double value=Scrub.Value;_seek=false;await _model.SeekAsync(value);if(!IsMouseOver)_leave.Start();}
    private async void KeyScrub(object sender,KeyEventArgs e){if(e.Key is Key.Left or Key.Right or Key.Home or Key.End or Key.PageDown or Key.PageUp)await _model.SeekAsync(Scrub.Value);}
    private void UpdateScrub()
    {
        if(!_expanded||_seek)return;
        Scrub.Value=_model.Position;
        TrackTime.Text=$"{FormatTime(Scrub.Value)} / {FormatTime(_model.Duration)}";
        static string FormatTime(double seconds){var t=TimeSpan.FromSeconds(seconds);return $"{(int)t.TotalMinutes}:{t.Seconds:00}";}
    }
    private void ActivateText(object s,MouseButtonEventArgs e)
    {
        var target=ParentOf<TextBoxBase>(e.OriginalSource as DependencyObject);
        if(target is null){ReleaseText(true);return;}
        if(_editing)return;
        _priorForeground=Native.GetForegroundWindow();_editing=true;Native.SetPassive(_hwnd,false);Native.SetForegroundWindow(_hwnd);target.Focus();
    }
    private void LoseActivation(object? s,EventArgs e){ReleaseText(false);if(_expanded&&_settings is null&&!PointerInside())SetExpanded(false);}
    private void ReleaseText(bool restore)
    {
        if(!_editing)return;_editing=false;
        if(_hwnd!=0)Native.SetPassive(_hwnd,true);
        Keyboard.ClearFocus();
        if(restore&&_priorForeground!=0&&Native.GetForegroundWindow()==_hwnd&&Native.IsWindow(_priorForeground))Native.SetForegroundWindow(_priorForeground);
    }
    private static T? ParentOf<T>(DependencyObject? obj) where T:DependencyObject
    {
        while(obj is not null){if(obj is T t)return t;obj=obj is Visual or System.Windows.Media.Media3D.Visual3D?VisualTreeHelper.GetParent(obj):LogicalTreeHelper.GetParent(obj);}
        return null;
    }
    private void ShelfDragOver(object s,DragEventArgs e){e.Effects=e.Data.GetDataPresent(DataFormats.FileDrop)&&(e.AllowedEffects&DragDropEffects.Copy)!=0?DragDropEffects.Copy:DragDropEffects.None;e.Handled=true;}
    private void ShelfDrop(object s,DragEventArgs e){if(e.Data.GetData(DataFormats.FileDrop) is string[] paths)_model.AddFiles(paths);e.Handled=true;}
    private void ShelfDown(object s,MouseButtonEventArgs e){_dragStart=e.GetPosition(Shelf);_dragItem=ParentOf<ButtonBase>(e.OriginalSource as DependencyObject) is null?ParentOf<ListBoxItem>(e.OriginalSource as DependencyObject)?.DataContext as ShelfItem:null;}
    private void ShelfMove(object s,MouseEventArgs e)
    {
        if(e.LeftButton!=MouseButtonState.Pressed||_dragItem is not { } file)return;
        var delta=e.GetPosition(Shelf)-_dragStart;
        if(Math.Abs(delta.X)<SystemParameters.MinimumHorizontalDragDistance && Math.Abs(delta.Y)<SystemParameters.MinimumVerticalDragDistance)return;
        _dragItem=null; if(File.Exists(file.Path))_model.Guard(()=>DragDrop.DoDragDrop(Shelf,new DataObject(DataFormats.FileDrop,new[]{file.Path}),DragDropEffects.Copy));
    }
    private void StartTimer(object s,RoutedEventArgs e)=>_model.StartTimer(Minutes.Text);
    private void MuteMic(object s,RoutedEventArgs e)=>_model.ToggleMic();
    private void AddReminder(object s,RoutedEventArgs e){_model.AddReminder(NewReminder.Text);NewReminder.Clear();}
    private void ReminderKey(object s,KeyEventArgs e){if(e.Key==Key.Enter){AddReminder(s,e);e.Handled=true;}}
    private void ToggleStrip(object s,RoutedEventArgs e){_model.Settings.GameStrip=GameStrip.IsChecked==true;UpdateCompact();_=RefreshAsync();PersistSettings();}
    private void OpenSettings(object s,RoutedEventArgs e)=>ShowSettings();
    private void ShowSettings()
    {
        _hover.Stop();_leave.Stop();ReleaseText(true);
        if(_settings is not null){_settings.Activate();return;}
        _model.Guard(()=>
        {
            var settings=new SettingsWindow(_model.Settings); _settings=settings;
            settings.Closed+=(_,_)=>{_settings=null;if(settings.Saved){PersistSettings();_model.ClipboardSettingsChanged();ApplyPreferences();_=RefreshAsync();}if(!IsMouseOver)SetExpanded(false);};
            settings.Show();settings.Activate();
        });
    }
    private void PersistSettings()=>_model.Guard(()=>LocalData.Save("settings.json",_model.Settings));
    private void ApplyPreferences()
    {
        var p=_model.Settings;bool acrylic=p.Theme==IslandTheme.Acrylic&&!SystemParameters.HighContrast&&Native.ApplyAcrylic(_hwnd,true);
        if(!acrylic)Native.ApplyAcrylic(_hwnd,false);
        Shell.Background=SystemParameters.HighContrast?SystemColors.WindowBrush:p.Theme==IslandTheme.Oled?Brushes.Black:acrylic?new SolidColorBrush(Color.FromArgb(0x19,0x21,0x26,0x2C)):new SolidColorBrush(Color.FromRgb(0x26,0x2B,0x33));
        GameStrip.IsChecked=p.GameStrip; if(!_expanded)ResizeTo(CompactWidth,CompactHeight,false);
        UpdateCompact();Place();
    }
    private async void ClosingWindow(object? sender,System.ComponentModel.CancelEventArgs e)
    {
        if(_closing)return;e.Cancel=true;_closing=true;
        _tick.Stop();_hover.Stop();_leave.Stop();_seekTimer.Stop();_hudTimer.Stop();_barsTimer.Stop();_resizeTimer.Stop();
        if(!_smoke)SystemEvents.DisplaySettingsChanged-=DisplayChanged;
        if(_clipboardListening)Native.RemoveClipboardFormatListener(_hwnd);
        if(_brightnessRegistration!=0)Native.UnregisterPowerSettingNotification(_brightnessRegistration);
        foreach(var id in _hotkeys)Native.UnregisterHotKey(_hwnd,id);
        _source?.RemoveHook(Messages);_settings?.Close();
        if(_tray is not null){_tray.Visible=false;_tray.ContextMenuStrip?.Dispose();_tray.Dispose();}
        try{await _model.DisposeAsync();}finally{_=Dispatcher.BeginInvoke(new Action(()=>Application.Current.Shutdown()));}
    }
    private async Task WaitForResizeAsync()
    {
        for(int i=0;i<60&&_resizeTimer.IsEnabled;i++)await Task.Delay(20);
        if(_resizeTimer.IsEnabled)throw new TimeoutException("Window did not finish resizing");
    }
    private void AssertCompact()
    {
        if(Compact.Visibility!=Visibility.Visible || Expanded.Visibility!=Visibility.Collapsed || !Native.SizeMatches(_hwnd,CompactWidth,CompactHeight))
            throw new InvalidOperationException("Compact HWND retained expanded dimensions");
    }
    private async Task SmokeAsync()
    {
        string dir=Path.Combine(Path.GetTempPath(),"OpenNotch-test-"+Guid.NewGuid().ToString("N"));
        string marker=Path.Combine(AppContext.BaseDirectory,"smoke-result.txt");
        try
        {
            if(_hwnd==0||!IsVisible)throw new InvalidOperationException("WPF window not created");
            ApplyPreferences();SetExpanded(true,false);UpdateLayout();if(Expanded.Visibility!=Visibility.Visible)throw new InvalidOperationException("Expanded layout did not show");
            SetExpanded(false); await WaitForResizeAsync(); AssertCompact();
            SetExpanded(true); await WaitForResizeAsync();
            if(Expanded.Visibility!=Visibility.Visible || !Native.SizeMatches(_hwnd,ExpandedWidth,ExpandedHeight))throw new InvalidOperationException("Expanded HWND dimensions are wrong");
            SetExpanded(false); await Task.Delay(50); SetExpanded(true); await Task.Delay(50); SetExpanded(false);
            await WaitForResizeAsync(); AssertCompact();
            _model.SetDesignSample(DesignPreview.Artwork());
            UpdateLayout(); DesignPreview.Save(Shell,"OpenNotch-compact-preview.png");
            SetExpanded(true,false);UpdateScrub();UpdateLayout();DesignPreview.Save(Shell,"OpenNotch-expanded-preview.png");
            for(int i=0;i<Tabs.Items.Count;i++){Tabs.SelectedIndex=i;UpdateLayout();if(VisualTreeHelper.GetChildrenCount(Tabs)==0)throw new InvalidOperationException("Tab template did not load");}
            var settings=new SettingsWindow(_model.Settings);settings.ShowActivated=false;settings.Show();settings.UpdateLayout();settings.Close();
            SetExpanded(false,false);
            Directory.CreateDirectory(dir);string path=Path.Combine(dir,"test&file.txt");await File.WriteAllTextAsync(path,"open-notch-test");
            await using var server=new PhoneTransfer(); var share=await server.StartAsync([path],IPAddress.Loopback);
            using var client=new HttpClient(new HttpClientHandler{UseProxy=false}){Timeout=TimeSpan.FromSeconds(5)};
            if(!(await client.GetStringAsync(share.Link)).Contains("test&amp;file.txt") || share.Qr.PixelWidth<30)throw new InvalidOperationException("Phone page or QR generation failed");
            if(await client.GetStringAsync(share.Link+"/0")!="open-notch-test")throw new InvalidOperationException("File download failed");
            using var missing=await client.GetAsync(share.Link+"/2");using var denied=await client.GetAsync(new Uri(new Uri(share.Link),"/wrong/0"));
            if(missing.StatusCode!=HttpStatusCode.NotFound||denied.StatusCode!=HttpStatusCode.NotFound)throw new InvalidOperationException("Unexpected access outside the share");
            await server.StopAsync();
            try { using var response=await client.GetAsync(share.Link);throw new InvalidOperationException("Server still responds after stop"); } catch(HttpRequestException) { }
            await File.WriteAllTextAsync(marker,"PASS: WPF startup, all tabs and Settings, design previews, animated native collapse, interrupted transitions, QR generation, escaped file list, download, route rejection, and listener shutdown.");
        }
        catch(Exception ex){await File.WriteAllTextAsync(marker,"FAIL: "+ex);Environment.ExitCode=1;}
        finally{if(Directory.Exists(dir))Directory.Delete(dir,true);Close();}
    }
}