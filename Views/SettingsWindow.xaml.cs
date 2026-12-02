using Microsoft.Win32;
using OpenNotch.Services;
using Forms=System.Windows.Forms;
namespace OpenNotch.Views;
public partial class SettingsWindow : Window
{
    public sealed record MonitorOption(string? Device,string Label);
    private readonly Preferences _model;
    private readonly List<TextBox> _slots=[];
    public bool Saved {get;private set;}
    public SettingsWindow(Preferences model)
    {
        _model=model;InitializeComponent();
        ThemeChoice.ItemsSource=Enum.GetValues<IslandTheme>();ThemeChoice.SelectedItem=model.Theme;
        ShapeChoice.ItemsSource=Enum.GetValues<IslandShape>();ShapeChoice.SelectedItem=model.Shape;
        var displays=new List<MonitorOption>{new(null,"Primary monitor (automatic)")};
        displays.AddRange(Forms.Screen.AllScreens.Select(s=>new MonitorOption(s.DeviceName,$"{s.DeviceName} · {s.Bounds.Width}×{s.Bounds.Height}{(s.Primary?" · Primary":"")}")));
        MonitorChoice.ItemsSource=displays;MonitorChoice.SelectedItem=displays.FirstOrDefault(m=>m.Device==model.Monitor)??displays[0];
        Delay.Text=model.HoverDelay.ToString();Startup.IsChecked=LocalData.Startup;Clock24.IsChecked=model.Clock24;Capture.IsChecked=model.CaptureClipboard;Persistent.IsChecked=model.SaveClipboard;PresentMon.Text=model.PresentMonCsv??"";
        for(int i=0;i<6;i++)
        {
            var row=new DockPanel{Margin=new Thickness(0,1,0,1)};
            var label=new TextBlock{Text=$"{i+1}.",Width=24,VerticalAlignment=VerticalAlignment.Center};DockPanel.SetDock(label,Dock.Left);row.Children.Add(label);
            var browse=new Button{Content="Browse…",Padding=new Thickness(6,1,6,1)};DockPanel.SetDock(browse,Dock.Right);row.Children.Add(browse);
            var value=new TextBox{Text=model.Shortcuts[i]??"",VerticalContentAlignment=VerticalAlignment.Center};System.Windows.Automation.AutomationProperties.SetName(value,$"Shortcut {i+1} path");row.Children.Add(value);_slots.Add(value);
            browse.Click+=(_,_)=>{var dialog=new OpenFileDialog{Filter="Applications and shortcuts|*.exe;*.lnk|All files|*.*"};if(dialog.ShowDialog(this)==true)value.Text=dialog.FileName;};
            Shortcuts.Children.Add(row);
        }
    }
    private void Cancel(object s,RoutedEventArgs e)=>Close();
    private void Save(object s,RoutedEventArgs e)
    {
        if(!int.TryParse(Delay.Text,out int delay)||delay<0||delay>2000){Error.Text="Enter a hover delay from 0 to 2000 milliseconds.";return;}
        string csv=PresentMon.Text.Trim();
        if(csv.Length>0&&!Path.IsPathFullyQualified(csv)){Error.Text="The PresentMon CSV needs an absolute file path.";return;}
        var shortcuts=_slots.Select(t=>t.Text.Trim()).ToArray();
        for(int i=0;i<shortcuts.Length;i++)if(shortcuts[i].Length>0&&(!Path.IsPathFullyQualified(shortcuts[i])||!File.Exists(shortcuts[i]))){Error.Text=$"Shortcut {i+1} needs an existing absolute file path.";return;}
        try{if(LocalData.Startup!=(Startup.IsChecked==true))LocalData.Startup=Startup.IsChecked==true;}
        catch(Exception ex){Error.Text=ex.Message;return;}
        _model.Theme=(IslandTheme)ThemeChoice.SelectedItem;_model.Shape=(IslandShape)ShapeChoice.SelectedItem;_model.Monitor=(MonitorChoice.SelectedItem as MonitorOption)?.Device;
        _model.HoverDelay=delay;_model.Clock24=Clock24.IsChecked==true;_model.CaptureClipboard=Capture.IsChecked==true;_model.SaveClipboard=Persistent.IsChecked==true;
        _model.PresentMonCsv=csv.Length==0?null:csv;_model.Shortcuts=shortcuts;Saved=true;Close();
    }
}