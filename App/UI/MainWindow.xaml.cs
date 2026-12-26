using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using Microsoft.Win32;

namespace NetPilot.UI;

public partial class MainWindow : Window
{
    private readonly MonitorService service = new();
    private readonly DashboardViewModel viewModel;
    private readonly CancellationTokenSource stop = new();
    private Task? monitorTask;
    private bool closing;
    private bool closed;
    private bool? dark;

    public MainWindow()
    {
        InitializeComponent();
        Width = Math.Min(Width, SystemParameters.WorkArea.Width);
        Height = Math.Min(Height, SystemParameters.WorkArea.Height);
        viewModel = new DashboardViewModel(service);
        DataContext = viewModel;
        viewModel.PreferencesChanged += ApplyTheme;
        ApplyTheme();
        SourceInitialized += (_, _) => UpdateTitleBar(dark == true);
        SystemEvents.UserPreferenceChanged += OnSystemPreferenceChanged;
        Loaded += StartMonitoring;
        Closing += StopMonitoring;
    }

    private void StartMonitoring(object sender, RoutedEventArgs e)
    {
        if (monitorTask is not null) return;
        service.Updated += OnDashboardUpdated;
        monitorTask = MonitorAsync();
    }

    private async Task MonitorAsync()
    {
        try
        {
            await Task.Run(() => service.RunAsync(stop.Token), stop.Token);
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested) { }
        catch (Exception)
        {
            if (!closing) viewModel.Report("MonitorError");
        }
    }

    private void OnDashboardUpdated(Dashboard dashboard)
    {
        Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Background, () =>
        {
            if (!closing) viewModel.Update(dashboard);
        });
    }

    private async void StopMonitoring(object? sender, CancelEventArgs e)
    {
        if (closed) return;
        e.Cancel = true;
        if (closing) return;
        closing = true;
        service.Updated -= OnDashboardUpdated;
        SystemEvents.UserPreferenceChanged -= OnSystemPreferenceChanged;
        stop.Cancel();
        if (monitorTask is not null) await monitorTask;
        stop.Dispose();
        closed = true;
        await Dispatcher.InvokeAsync(Close);
    }

    private async void ExportClick(object sender, RoutedEventArgs e)
    {
        var dialog = new SaveFileDialog
        {
            DefaultExt = ".csv",
            Filter = viewModel.Text["Csv"] + " (*.csv)|*.csv",
            FileName = $"NetPilot-{DateTime.Now:yyyy-MM-dd}.csv",
            AddExtension = true
        };
        if (dialog.ShowDialog(this) == true) await viewModel.ExportAsync(dialog.FileName);
    }

    private void OnSystemPreferenceChanged(object sender, UserPreferenceChangedEventArgs e)
    {
        if (service.Current.Theme == "System")
            Dispatcher.BeginInvoke(ApplyTheme);
    }

    private void ApplyTheme()
    {
        var mode = service.Current.Theme;
        var newDark = mode == "Dark" || (mode == "System" && SystemIsDark());
        if (dark == newDark) return;
        dark = newDark;
        SetColor("Canvas", newDark ? "#18191D" : "#F5F6F8");
        SetColor("Panel", newDark ? "#202126" : "#FFFFFF");
        SetColor("PanelAlt", newDark ? "#292B32" : "#F7FAFD");
        SetColor("Stroke", newDark ? "#35373E" : "#DBE4EF");
        SetColor("Ink", newDark ? "#F3F7FF" : "#192A3E");
        SetColor("Muted", newDark ? "#ACAFBB" : "#536985");
        SetColor("Accent", newDark ? "#84BDFF" : "#2458CF");
        SetColor("AccentSoft", newDark ? "#253851" : "#E6EFFF");
        SetColor("DownloadColor", newDark ? "#71B5FF" : "#3060E3");
        SetColor("UploadColor", newDark ? "#FFB567" : "#B45512");
        SetColor("Positive", newDark ? "#68DABD" : "#007D63");
        SetColor("Negative", newDark ? "#FF8F9E" : "#B93556");
        SetColor("Caution", newDark ? "#FFC37C" : "#8C5300");
        SetColor("Shade", newDark ? "#BA080C13" : "#96162438");
        Graph.InvalidateVisual();
        UpdateTitleBar(newDark);
    }

    private void SetColor(string key, string hex)
    {
        var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
        brush.Freeze();
        Resources[key] = brush;
    }

    private void UpdateTitleBar(bool useDark)
    {
        var handle = new WindowInteropHelper(this).Handle;
        if (handle == IntPtr.Zero) return;
        var value = useDark ? 1 : 0;
        _ = DwmSetWindowAttribute(handle, 20, ref value, sizeof(int));
    }

    private static bool SystemIsDark()
    {
        try
        {
            return Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize",
                "AppsUseLightTheme", 1) is 0;
        }
        catch (UnauthorizedAccessException) { return false; }
        catch (System.Security.SecurityException) { return false; }
        catch (System.IO.IOException) { return false; }
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);
}
