using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using Microsoft.Win32;

namespace NetPilot.UI;

public partial class MainWindow : Window
{
    private readonly MonitorService service;
    private readonly DashboardViewModel viewModel;
    private readonly CancellationTokenSource stop = new();
    private Task? monitorTask;
    private Task exportTask = Task.CompletedTask;
    private bool closing;
    private bool closed;
    private bool? dark;
    private TrayIcon? tray;
    private WindowState restoreState;
    internal MonitorService Monitor => service;
    internal CancellationToken Lifetime => stop.Token;
    internal Dashboard? Latest { get; private set; }

    public MainWindow() : this(new MonitorService()) { }

    internal MainWindow(MonitorService service)
    {
        this.service = service;
        InitializeComponent();
        Width = Math.Min(Width, SystemParameters.WorkArea.Width);
        Height = Math.Min(Height, SystemParameters.WorkArea.Height);
        Shell.SizeChanged += (_, e) =>
        {
            bool compact = e.NewSize.Width < 980;
            Breadcrumb.Visibility = compact ? Visibility.Collapsed : Visibility.Visible;
            Shell.ColumnDefinitions[0].Width = new GridLength(compact ? 218 : 270);
        };
        viewModel = new DashboardViewModel(service);
        DataContext = viewModel;
        viewModel.PreferencesChanged += () =>
        {
            ApplyTheme();
            HistoryView.RefreshPreferences();
        };
        ApplyTheme();
        SourceInitialized += (_, _) => UpdateTitleBar(dark == true);
        SystemEvents.UserPreferenceChanged += OnSystemPreferenceChanged;
        Loaded += StartMonitoring;
        Closing += StopMonitoring;
        StateChanged += WindowStateChanged;
    }

    private void WindowStateChanged(object? sender, EventArgs e)
    {
        if (closing) return;
        if (WindowState != WindowState.Minimized)
        {
            restoreState = WindowState;
            tray?.Dispose();
            tray = null;
            return;
        }
        if (!service.Current.MinimizeToTray || tray != null) return;
        try
        {
            tray = new TrayIcon(service.Current.Language, RestoreFromTray, Close);
            Hide();
        }
        catch (Exception ex) when (ex is Win32Exception or System.IO.IOException or ArgumentException)
        {
            // Leave the minimized window on the taskbar if the notification area is unavailable.
            tray?.Dispose();
            tray = null;
        }
    }

    private void RestoreFromTray()
    {
        if (closing) return;
        Show();
        WindowState = restoreState;
        Activate();
        if (Latest != null) viewModel.Update(Latest);
    }

    private void NavigateToAdapter(object sender, RoutedEventArgs e)
    {
        if (viewModel.ShowSettings && viewModel.CanSave)
            viewModel.CloseSettings.Execute(null);
    }

    private void AdapterKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == System.Windows.Input.Key.Enter) NavigateToAdapter(sender, e);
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
            if (closing) return;
            Latest = dashboard;
            if (WindowState == WindowState.Minimized) return;
            viewModel.Update(dashboard);
            HistoryView.OnSnapshot(dashboard);
        });
    }

    private async void StopMonitoring(object? sender, CancelEventArgs e)
    {
        if (closed) return;
        e.Cancel = true;
        if (closing) return;
        closing = true;
        tray?.Dispose();
        tray = null;
        service.Updated -= OnDashboardUpdated;
        SystemEvents.UserPreferenceChanged -= OnSystemPreferenceChanged;
        stop.Cancel();
        if (monitorTask is not null) await monitorTask;
        await Task.WhenAll(exportTask, HistoryView.PendingExport);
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
        if (!exportTask.IsCompleted || dialog.ShowDialog(this) != true || closing) return;
        exportTask = viewModel.ExportAsync(dialog.FileName, stop.Token);
        await exportTask;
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
        var variant = newDark ? "Dark" : "Light";
        var theme = new ResourceDictionary
        {
            Source = new Uri($"/PresentationFramework.Fluent;component/Themes/Fluent.{variant}.xaml", UriKind.Relative)
        };
        Resources.MergedDictionaries.Clear();
        Resources.MergedDictionaries.Add(theme);
        SetColor("Canvas", newDark ? "#202020" : "#F3F3F3");
        SetColor("Panel", newDark ? "#2B2B2B" : "#FBFBFB");
        SetColor("PanelAlt", newDark ? "#303030" : "#EBEBEB");
        SetColor("Stroke", newDark ? "#1B1B1B" : "#E5E5E5");
        SetColor("Ink", newDark ? "#FFFFFF" : "#1A1A1A");
        SetColor("Muted", newDark ? "#C6C6C6" : "#5D5D5D");
        SetColor("Accent", newDark ? "#60CDFF" : "#0067C0");
        SetColor("OnAccent", newDark ? "#141414" : "#FFFFFF");
        SetColor("AccentSoft", newDark ? "#373737" : "#E5E5E5");
        SetColor("DownloadColor", newDark ? "#71B5FF" : "#3060E3");
        SetColor("UploadColor", newDark ? "#FFB567" : "#B45512");
        SetColor("Positive", newDark ? "#68DABD" : "#007D63");
        SetColor("Caution", newDark ? "#FFC37C" : "#8C5300");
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
