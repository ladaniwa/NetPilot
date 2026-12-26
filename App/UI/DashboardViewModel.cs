using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Windows.Input;

namespace NetPilot.UI;

internal sealed class DashboardViewModel : INotifyPropertyChanged
{
    private readonly MonitorService service;
    private Dashboard snapshot = new([], [], false, false);
    private AdapterRow? selected;
    private bool showSettings;
    private string? selectedAliasId;
    private string aliasText = "";
    private string? feedback;
    private bool busy;

    public DashboardViewModel(MonitorService service)
    {
        this.service = service;
        Text = new UiText(service.Current.Language);
        OpenSettings = new ActionCommand(_ => { if (!ShowSettings) EditSettings(); });
        CloseSettings = new ActionCommand(_ => ShowSettings = false);
        SaveSettings = new ActionCommand(_ => _ = SaveAsync());
        ApplyAlias = new ActionCommand(_ => StageAlias());
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    public event Action? PreferencesChanged;
    public UiText Text { get; private set; }
    public ObservableCollection<AdapterRow> Adapters { get; } = [];
    public IReadOnlyList<EventRow> Events => snapshot.Events.OrderByDescending(item => item.Time).Take(40).Select(item => new EventRow(
        item.Time.LocalDateTime.ToString("dd.MM HH:mm:ss", Text.Culture), Alias(item.Id, item.Name),
        StatusText(item.Status), item.Status == Reach.Online, item.Status == Reach.Down)).ToArray();
    public bool HasEvents => snapshot.Events.Count > 0;
    public bool HasAdapter => selected is not null;
    public string ActiveName => selected?.Name ?? Text["NoAdapter"];
    public string Kind => selected?.Kind ?? "—";
    public string ConnectionSummary => selected is null ? "" :
        (ActiveName == Kind ? "" : $"  ·  {Kind}") + (IsDown ? "" : $"  ·  {Duration}");
    public string Status => StatusText(selected?.Data.Status);
    public bool IsOnline => selected?.Data.Status == Reach.Online;
    public bool IsDown => selected?.Data.Status == Reach.Down;
    public bool EmptyChart => !History.Any(p => p.DownMbps.HasValue || p.UpMbps.HasValue);
    public string ChartMessage => IsDown ? Text["Offline"] : Text["Waiting"];
    public string Download => Rate(selected?.Data.DownMbps);
    public string Upload => Rate(selected?.Data.UpMbps);
    public string Ping => Metric(selected?.Data.PingMs);
    public string Jitter => Metric(selected?.Data.JitterMs);
    public string Loss => Metric(selected?.Data.LossPercent);
    public string Received => Bytes(selected?.Data.ReceivedBytes);
    public string Sent => Bytes(selected?.Data.SentBytes);
    public string Duration => selected?.Data is { IsUp: true } adapter
        ? string.Format(Text.Culture, "{0:00}:{1:00}:{2:00}",
            Math.Floor(adapter.Duration.TotalHours), adapter.Duration.Minutes, adapter.Duration.Seconds)
        : "—";
    public string Addresses => Field(selected?.Data.Addresses);
    public string Gateways => Field(selected?.Data.Gateways);
    public string Route => Field(selected?.Data.Route);
    public IReadOnlyList<PointSample> History => selected?.Data.Graph ?? [];
    public string Gaming => Suitability(maxPing: 55, maxJitter: 12, maxLoss: 1);
    public string Streaming => Suitability(maxPing: 180, maxJitter: 35, maxLoss: 3);
    public string Downloads => Suitability(maxPing: 250, maxJitter: 65, maxLoss: 5);
    public IReadOnlyList<MetricRow> ProbeMetrics =>
        [new(Text["Ping"], Ping, Text["Ms"]), new(Text["Jitter"], Jitter, Text["Ms"]), new(Text["Loss"], Loss, "%")];
    public IReadOnlyList<MetricRow> SessionMetrics =>
        [new(Text["Duration"], Duration, ""), new(Text["Received"], Received, ""), new(Text["Sent"], Sent, "")];
    public string Warning => string.Join(" · ", new[]
    {
        snapshot.NetworkError ? Text["NetworkError"] : "",
        snapshot.StorageError ? Text["StorageError"] : "",
    }.Where(line => line.Length > 0));
    public bool HasWarning => Warning.Length > 0;
    public string? Feedback { get => feedback; private set { feedback = value; Notify(); Notify(nameof(HasFeedback)); } }
    public bool HasFeedback => !string.IsNullOrEmpty(Feedback);
    public ICommand OpenSettings { get; }
    public ICommand CloseSettings { get; }
    public ICommand SaveSettings { get; }
    public ICommand ApplyAlias { get; }
    public bool CanSave => !busy;

    public AdapterRow? Selected
    {
        get => selected;
        set
        {
            if (selected == value) return;
            selected = value;
            Notify();
            NotifyMetrics();
        }
    }

    public bool ShowSettings
    {
        get => showSettings;
        set { showSettings = value; Notify(); Notify(nameof(ShowDashboard)); }
    }
    public bool ShowDashboard => !ShowSettings;

    public IReadOnlyList<Option> Languages => [new("ru", "Русский"), new("en", "English")];
    public IReadOnlyList<Option> Themes => [new("System", Text["System"]), new("Light", Text["Light"]), new("Dark", Text["Dark"])];
    public IReadOnlyList<Option> AliasOptions { get; private set; } = [];
    public string EditLanguage { get; set; } = "ru";
    public string EditTheme { get; set; } = "System";
    public string EditInterval { get; set; } = "";
    public string EditRetention { get; set; } = "";
    public bool EditProbes { get; set; }
    private Dictionary<string, string> EditAliases { get; set; } = new(StringComparer.Ordinal);

    public string? SelectedAliasId
    {
        get => selectedAliasId;
        set
        {
            selectedAliasId = value;
            AliasText = value is not null ? EditAliases.GetValueOrDefault(value, "") : "";
            Notify();
        }
    }

    public string AliasText { get => aliasText; set { aliasText = value; Notify(); } }

    public void Update(Dashboard dashboard)
    {
        bool eventsChanged = ReferenceEquals(snapshot, dashboard) || !snapshot.Events.SequenceEqual(dashboard.Events);
        snapshot = dashboard;
        var adapters = dashboard.Adapters.ToDictionary(item => item.Id, StringComparer.Ordinal);
        var selectedId = Selected?.Id;
        foreach (var row in Adapters.ToArray())
        {
            if (adapters.Remove(row.Id, out var adapter))
                UpdateRow(row, adapter);
            else
                Adapters.Remove(row);
        }

        foreach (var adapter in dashboard.Adapters.Where(item => adapters.ContainsKey(item.Id)))
        {
            var row = new AdapterRow(adapter);
            UpdateRow(row, adapter);
            Adapters.Add(row);
        }

        Selected = Adapters.FirstOrDefault(row => row.Id == selectedId)
            ?? Adapters.FirstOrDefault(row => row.Data.Status == Reach.Online)
            ?? Adapters.FirstOrDefault(row => row.Data.IsUp)
            ?? Adapters.FirstOrDefault();
        if (eventsChanged)
        {
            Notify(nameof(Events));
            Notify(nameof(HasEvents));
        }
        Notify(nameof(Warning));
        Notify(nameof(HasWarning));
        NotifyMetrics();
    }

    public void Report(string messageKey) => Feedback = Text[messageKey];

    public async Task ExportAsync(string path)
    {
        try
        {
            await service.ExportAsync(path);
            Report("Exported");
        }
        catch (Exception)
        {
            Report("ExportError");
        }
    }

    private void EditSettings()
    {
        var current = service.Current;
        EditLanguage = current.Language;
        EditTheme = current.Theme;
        EditInterval = current.IntervalSeconds.ToString(Text.Culture);
        EditRetention = current.RetentionDays.ToString(Text.Culture);
        EditProbes = current.ProbesEnabled;
        EditAliases = new Dictionary<string, string>(current.Aliases ?? [], StringComparer.Ordinal);
        var options = Adapters.Select(row => new Option(row.Id, row.Data.Name)).ToList();
        options.AddRange(EditAliases.Keys.Where(id => options.All(option => option.Id != id))
            .Select(id => new Option(id, EditAliases[id])));
        AliasOptions = options;
        foreach (var property in new[] { nameof(EditLanguage), nameof(EditTheme), nameof(EditInterval),
            nameof(EditRetention), nameof(EditProbes), nameof(AliasOptions) })
            Notify(property);
        SelectedAliasId = Selected?.Id ?? options.FirstOrDefault()?.Id;
        Feedback = null;
        ShowSettings = true;
    }

    private void StageAlias()
    {
        if (SelectedAliasId is not { } id) return;
        var value = AliasText.Trim();
        if (value.Length == 0)
            EditAliases.Remove(id);
        else
            EditAliases[id] = value;
    }

    private async Task SaveAsync()
    {
        if (busy) return;
        if (!int.TryParse(EditInterval, out var interval) || interval is < 1 or > 30 ||
            !int.TryParse(EditRetention, out var retention) || retention is < 1 or > 90)
        {
            Report("ValidationError");
            return;
        }

        StageAlias();
        busy = true;
        Notify(nameof(CanSave));
        try
        {
            await service.SaveAsync(new Settings(EditLanguage, EditTheme, interval, retention, new(EditAliases), EditProbes));
            Text = new UiText(EditLanguage);
            Notify(nameof(Text));
            Notify(nameof(Themes));
            Update(snapshot);
            PreferencesChanged?.Invoke();
            ShowSettings = false;
            Report("Saved");
        }
        catch (Exception)
        {
            Report("SaveError");
        }
        finally
        {
            busy = false;
            Notify(nameof(CanSave));
        }
    }

    private void UpdateRow(AdapterRow row, Adapter adapter) =>
        row.Update(adapter, Alias(adapter.Id, adapter.Name), KindText(adapter.Kind), StatusText(adapter.Status),
            $"↓ {Rate(adapter.DownMbps)}  ↑ {Rate(adapter.UpMbps)} {Text["RateUnit"]}");
    private string Alias(string id, string original)
    {
        var alias = service.Current.Aliases?.GetValueOrDefault(id);
        return string.IsNullOrWhiteSpace(alias) ? original : alias;
    }

    private string KindText(string kind) => kind switch
    {
        "Wireless80211" or "Wi-Fi" => "Wi-Fi",
        "Ethernet" or "GigabitEthernet" => "Ethernet",
        "Tunnel" => Text["Tunnel"],
        "Ppp" => "PPP",
        "Wwanpp" or "Wwanpp2" => "WWAN",
        _ => Text["Other"]
    };

    private string StatusText(Reach? status) => status switch
    {
        Reach.Online => Text["Online"],
        Reach.Down => Text["Down"],
        Reach.Disabled => Text["Disabled"],
        Reach.Unverified => Text["Unverified"],
        Reach.NoRoute => Text["NoRoute"],
        Reach.Timeout => Text["Timeout"],
        _ => Text["Pending"]
    };

    private string Suitability(double maxPing, double maxJitter, double maxLoss)
    {
        if (selected?.Data is not { Status: Reach.Online, PingMs: { } ping,
            JitterMs: { } jitter, LossPercent: { } loss })
            return Text["Insufficient"];
        if (loss > maxLoss) return Text["PacketLoss"];
        if (jitter > maxJitter) return Text["HighJitter"];
        if (ping > maxPing) return Text["HighLatency"];
        return Text["Suitable"];
    }

    private string Rate(double? rate) => rate?.ToString(rate < 1 ? "0.000" : "0.00", Text.Culture) ?? "—";
    private string Metric(double? value) => value?.ToString("0.#", Text.Culture) ?? "—";
    private static string Field(string? value) => string.IsNullOrWhiteSpace(value) ? "—" : value;

    private string Bytes(long? value)
    {
        if (value is null or < 0) return "—";
        var units = Text.Culture.Name == "ru-RU"
            ? new[] { "Б", "КиБ", "МиБ", "ГиБ", "ТиБ", "ПиБ", "ЭиБ" }
            : new[] { "B", "KiB", "MiB", "GiB", "TiB", "PiB", "EiB" };
        double amount = value.Value;
        var unit = 0;
        while (amount >= 1024 && unit < units.Length - 1)
        {
            amount /= 1024;
            unit++;
        }
        return amount.ToString(unit == 0 ? "0" : "0.#", Text.Culture) + " " + units[unit];
    }

    private void NotifyMetrics()
    {
        foreach (var property in new[]
        {
            nameof(HasAdapter), nameof(ActiveName), nameof(Kind), nameof(Status), nameof(IsOnline), nameof(IsDown),
            nameof(Download), nameof(Upload), nameof(Ping), nameof(Jitter), nameof(Loss), nameof(Received),
            nameof(Sent), nameof(Duration), nameof(Addresses), nameof(Gateways), nameof(Route), nameof(History),
            nameof(Gaming), nameof(Downloads), nameof(Streaming), nameof(ProbeMetrics), nameof(SessionMetrics),
            nameof(EmptyChart), nameof(ChartMessage), nameof(ConnectionSummary)
        })
            Notify(property);
    }

    private void Notify([CallerMemberName] string? name = null) => PropertyChanged?.Invoke(this, new(name));
}

internal sealed class AdapterRow(Adapter data) : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;
    public Adapter Data { get; private set; } = data;
    public string Id => Data.Id;
    public string Name { get; private set; } = data.Name;
    public string Kind { get; private set; } = data.Kind;
    public string Status { get; private set; } = "";
    public string Rates { get; private set; } = "";
    public bool IsOnline => Data.Status == Reach.Online;
    public bool IsDown => Data.Status == Reach.Down;
    public string Glyph => Data.Kind switch
    {
        "Wi-Fi" => "\uE701",
        "Wwanpp" or "Wwanpp2" => "\uE870",
        "Ethernet" or "GigabitEthernet" => "\uE839",
        _ => "\uE968"
    };

    public void Update(Adapter adapter, string name, string kind, string status, string rates)
    {
        var changed = Name != name || Kind != kind || Status != status || Rates != rates || Data.Status != adapter.Status;
        Data = adapter;
        Name = name;
        Kind = kind;
        Status = status;
        Rates = rates;
        if (changed) PropertyChanged?.Invoke(this, new(null));
    }
}

internal sealed record Option(string Id, string Label);
internal sealed record EventRow(string Time, string Name, string Status, bool IsOnline, bool IsDown);
internal sealed record MetricRow(string Label, string Value, string Unit);

internal sealed class ActionCommand(Action<object?> action) : ICommand
{
    public event EventHandler? CanExecuteChanged { add { } remove { } }
    public bool CanExecute(object? parameter) => true;
    public void Execute(object? parameter) => action(parameter);
}
