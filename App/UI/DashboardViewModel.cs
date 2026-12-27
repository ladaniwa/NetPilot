using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Windows.Input;

namespace NetPilot.UI;

internal sealed class DashboardViewModel : INotifyPropertyChanged
{
    private readonly MonitorService service;
    private readonly Dictionary<string, string> knownNames = new(StringComparer.Ordinal);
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
        PinSelected = new ActionCommand(_ =>
        {
            if (Selected is { } row) _ = SetPinnedAsync(row.Id, true);
        });
        Unpin = new ActionCommand(id =>
        {
            if (id is string adapterId) _ = SetPinnedAsync(adapterId, false);
        });
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    public event Action? PreferencesChanged;
    public UiText Text { get; private set; }
    public ObservableCollection<AdapterRow> Adapters { get; } = [];
    public ObservableCollection<ComparisonCard> ComparisonCards { get; } = [];
    public ComparisonTimeline ComparisonTimeline { get; private set; } = new(DateTimeOffset.UtcNow, 1);
    public bool CanPinSelected => !busy && Selected is { } row && ComparisonCards.Count < 2 &&
        ComparisonCards.All(card => card.Id != row.Id);
    public string ComparisonHint => Text[ComparisonCards.Count switch
    {
        0 => "CompareEmpty",
        1 => "CompareOne",
        _ => "CompareTimeline"
    }];
    public bool HasAdapter => selected is not null;
    public string ActiveName => selected?.Name ?? Text[snapshot.Adapters.Count > 0 ? "NoVisibleAdapters" : "NoAdapter"];
    public string Kind => selected?.Kind ?? "—";
    public string ConnectionSummary => selected is null ? "" :
        (ActiveName == Kind ? "" : $"  ·  {Kind}") + (IsDown ? "" : $"  ·  {Duration}");
    public string Status => AdapterStatus(selected?.Data);
    public bool IsOnline => selected?.Data is { IsUp: true, Status: Reach.Online };
    public bool IsDown => selected?.Data is { IsUp: false };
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
    public string PrimaryCaption => ProbeCaption(selected?.Data);
    public IReadOnlyList<PointSample> History => selected?.Data.Graph ?? [];
    public string Gaming => GamingQuality(selected?.Data);
    public string Streaming => StreamingQuality(selected?.Data);
    public string Downloads => DownloadQuality(selected?.Data);
    public IReadOnlyList<MetricRow> ProbeMetrics =>
        TargetValues(selected?.Data.PingMs, selected?.Data.JitterMs, selected?.Data.LossPercent);
    public ProbeCard? Secondary => SecondaryProbe(selected?.Data);
    public bool HasSecondary => Secondary is not null;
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
    public ICommand PinSelected { get; }
    public ICommand Unpin { get; }
    public bool CanSave => !busy;

    public AdapterRow? Selected
    {
        get => selected;
        set
        {
            if (selected == value) return;
            selected = value;
            Notify();
            Notify(nameof(CanPinSelected));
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
    public IReadOnlyList<AdapterVisibility> EditAdapterVisibility { get; private set; } = [];
    public bool HasEditAdapters => EditAdapterVisibility.Count > 0;
    public string EditLanguage { get; set; } = "ru";
    public string EditTheme { get; set; } = "System";
    public string EditInterval { get; set; } = "";
    public string EditRetention { get; set; } = "";
    public bool EditProbes { get; set; }
    public string EditSecondaryTarget { get; set; } = "";
    public bool EditMinimizeToTray { get; set; }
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
        snapshot = dashboard;
        foreach (var adapter in dashboard.Adapters) knownNames[adapter.Id] = adapter.Name;
        var hidden = service.Current.HiddenIds ?? [];
        var visible = dashboard.Adapters.Where(item => !hidden.Contains(item.Id, StringComparer.Ordinal)).ToArray();
        var adapters = visible.ToDictionary(item => item.Id, StringComparer.Ordinal);
        var selectedId = Selected?.Id;
        foreach (var row in Adapters.ToArray())
        {
            if (adapters.Remove(row.Id, out var adapter))
                UpdateRow(row, adapter);
            else
                Adapters.Remove(row);
        }

        foreach (var adapter in visible.Where(item => adapters.ContainsKey(item.Id)))
        {
            var row = new AdapterRow(adapter);
            UpdateRow(row, adapter);
            Adapters.Add(row);
        }

        Selected = Adapters.FirstOrDefault(row => row.Id == selectedId)
            ?? Adapters.FirstOrDefault(row => row.Data.Status == Reach.Online)
            ?? Adapters.FirstOrDefault(row => row.Data.IsUp)
            ?? Adapters.FirstOrDefault();
        UpdateComparison();
        Notify(nameof(Warning));
        Notify(nameof(HasWarning));
        NotifyMetrics();
    }

    public void Report(string messageKey) => Feedback = Text[messageKey];

    public async Task ExportAsync(string path, CancellationToken token)
    {
        try
        {
            await service.ExportAsync(path, token);
            Report("Exported");
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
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
        EditSecondaryTarget = current.SecondaryTarget ?? "";
        EditMinimizeToTray = current.MinimizeToTray;
        EditAliases = new Dictionary<string, string>(current.Aliases ?? [], StringComparer.Ordinal);
        var options = snapshot.Adapters.Select(adapter => new Option(adapter.Id, adapter.Name)).ToList();
        options.AddRange(EditAliases.Keys.Where(id => options.All(option => option.Id != id))
            .Select(id => new Option(id, EditAliases[id])));
        AliasOptions = options;
        var hidden = current.HiddenIds ?? [];
        EditAdapterVisibility = snapshot.Adapters.Select(adapter => adapter.Id).Concat(hidden)
            .Distinct(StringComparer.Ordinal)
            .Select(id => new AdapterVisibility(id, Alias(id, knownNames.GetValueOrDefault(id, id)),
                !hidden.Contains(id, StringComparer.Ordinal))).ToArray();
        foreach (var property in new[] { nameof(EditLanguage), nameof(EditTheme), nameof(EditInterval),
            nameof(EditRetention), nameof(EditProbes), nameof(EditSecondaryTarget), nameof(EditMinimizeToTray),
            nameof(EditAdapterVisibility), nameof(HasEditAdapters), nameof(AliasOptions) })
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

    internal async Task SaveAsync()
    {
        if (busy) return;
        if (!int.TryParse(EditInterval, out var interval) || interval is < 1 or > 30 ||
            !int.TryParse(EditRetention, out var retention) || retention is < 1 or > 90)
        {
            Report("ValidationError");
            return;
        }

        var target = EditSecondaryTarget.Trim();
        if (target.Length > 0 && !ProbeTargets.IsValidSecondary(target))
        {
            Report("InvalidSecondaryTarget");
            return;
        }

        StageAlias();
        var current = service.Current;
        var hidden = EditAdapterVisibility.Where(item => !item.IsVisible).Select(item => item.Id).ToArray();
        if (!await SavePreferencesAsync(current with
        {
            Language = EditLanguage,
            Theme = EditTheme,
            IntervalSeconds = interval,
            RetentionDays = retention,
            Aliases = new(EditAliases),
            ProbesEnabled = EditProbes,
            SecondaryTarget = target.Length > 0 ? target : null,
            MinimizeToTray = EditMinimizeToTray,
            HiddenIds = hidden,
            PinnedIds = (current.PinnedIds ?? []).Except(hidden, StringComparer.Ordinal).ToArray()
        })) return;

        ShowSettings = false;
        Report("Saved");
    }

    public async Task SetPinnedAsync(string adapterId, bool pinned)
    {
        if (busy) return;
        var current = service.Current;
        var ids = PinnedIds();
        bool wasPinned = ids.Contains(adapterId, StringComparer.Ordinal);
        if (wasPinned == pinned) return;
        if (pinned && (ids.Length >= 2 || !Adapters.Any(row => row.Id == adapterId))) return;

        string[] next = pinned ? [.. ids, adapterId] : ids.Where(id => id != adapterId).ToArray();
        await SavePreferencesAsync(current with { PinnedIds = next });
    }

    private async Task<bool> SavePreferencesAsync(Settings settings)
    {
        SetBusy(true);
        try
        {
            await service.SaveAsync(settings);
            if (Text.Culture.TwoLetterISOLanguageName != service.Current.Language)
            {
                Text = new UiText(service.Current.Language);
                Notify(nameof(Text));
                Notify(nameof(Themes));
                Notify(nameof(ComparisonHint));
            }
            Update(snapshot);
            PreferencesChanged?.Invoke();
            Feedback = null;
            return true;
        }
        catch (Exception)
        {
            Report("SaveError");
            return false;
        }
        finally { SetBusy(false); }
    }

    private void SetBusy(bool value)
    {
        busy = value;
        Notify(nameof(CanSave));
        Notify(nameof(CanPinSelected));
    }

    private string[] PinnedIds() => (service.Current.PinnedIds ?? [])
        .Except(service.Current.HiddenIds ?? [], StringComparer.Ordinal).Take(2).ToArray();

    private void UpdateComparison()
    {
        var ids = PinnedIds();
        if (!ComparisonCards.Select(card => card.Id).SequenceEqual(ids, StringComparer.Ordinal))
        {
            ComparisonCards.Clear();
            foreach (var id in ids) ComparisonCards.Add(new(id));
            Notify(nameof(ComparisonHint));
            Notify(nameof(CanPinSelected));
        }

        foreach (var card in ComparisonCards)
        {
            var data = snapshot.Adapters.FirstOrDefault(adapter => adapter.Id == card.Id);
            card.Update(Alias(card.Id, knownNames.GetValueOrDefault(card.Id, Text["UnavailableAdapter"])),
                AdapterStatus(data, missing: true), data,
                [new(Text["Download"], Rate(data?.DownMbps), Text["RateUnit"]),
                    new(Text["Upload"], Rate(data?.UpMbps), Text["RateUnit"])],
                TargetValues(data?.PingMs, data?.JitterMs, data?.LossPercent),
                [new(Text["Gaming"], GamingQuality(data), ""), new(Text["Streaming"], StreamingQuality(data), ""),
                    new(Text["Downloads"], DownloadQuality(data), "")], ProbeCaption(data), SecondaryProbe(data));
        }

        ComparisonTimeline = ComparisonTimeline.Create(DateTimeOffset.UtcNow, ComparisonCards.SelectMany(card => card.History));
        Notify(nameof(ComparisonTimeline));
    }

    private void UpdateRow(AdapterRow row, Adapter adapter) =>
        row.Update(adapter, Alias(adapter.Id, adapter.Name), KindText(adapter.Kind), AdapterStatus(adapter),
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

    private string AdapterStatus(Adapter? adapter, bool missing = false) => adapter switch
    {
        null => Text[missing ? "UnavailableAdapter" : "Pending"],
        { IsUp: false } => Text["Down"],
        _ => $"{ProbeTargets.Primary} · {StatusText(adapter.Status)}"
    };

    private IReadOnlyList<MetricRow> TargetValues(double? ping, double? jitter, double? loss) =>
        [new(Text["Ping"], Metric(ping), Text["Ms"]), new(Text["Jitter"], Metric(jitter), Text["Ms"]),
            new(Text["Loss"], Metric(loss), "%")];

    private string ProbeCaption(Adapter? adapter) => adapter?.PrimaryTime is { } time && time > DateTimeOffset.MinValue
        ? $"{Text["Probe"]} · {time.LocalDateTime.ToString("T", Text.Culture)}" : Text["Probe"];

    private ProbeCard? SecondaryProbe(Adapter? adapter)
    {
        if (adapter is null || service.Current.SecondaryTarget is not { Length: > 0 } target) return null;
        var sample = adapter.IsUp && service.Current.ProbesEnabled ? adapter.Secondary : null;
        if (sample?.Target != target) sample = null;
        var status = adapter.IsUp
            ? sample?.Status ?? (service.Current.ProbesEnabled ? (Reach?)null : Reach.Disabled)
            : Reach.Down;
        if (sample is { Time: var time, Status: Reach.Unverified } && time == DateTimeOffset.MinValue) status = null;
        return new($"{Text["SecondaryTarget"]} · {target}", StatusText(status),
            TargetValues(sample?.PingMs, sample?.JitterMs, sample?.LossPercent),
            Field(sample?.Route), sample is { } measurement && measurement.Time > DateTimeOffset.MinValue
                ? measurement.Time.LocalDateTime.ToString("T", Text.Culture) : "—");
    }

    private string GamingQuality(Adapter? data) => Suitability(data, 55, 12, 1);
    private string StreamingQuality(Adapter? data) => Suitability(data, 180, 35, 3);
    private string DownloadQuality(Adapter? data) => Suitability(data, 250, 65, 5);

    private string Suitability(Adapter? data, double maxPing, double maxJitter, double maxLoss)
    {
        if (data is not { IsUp: true, Status: Reach.Online, PingMs: { } ping,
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
            nameof(EmptyChart), nameof(ChartMessage), nameof(ConnectionSummary), nameof(PrimaryCaption), nameof(Secondary), nameof(HasSecondary)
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
    public bool IsOnline => Data.IsUp && Data.Status == Reach.Online;
    public bool IsDown => !Data.IsUp;
    public string Glyph => Data.Kind switch
    {
        "Wi-Fi" => "\uE701",
        "Wwanpp" or "Wwanpp2" => "\uE870",
        "Ethernet" or "GigabitEthernet" => "\uE839",
        _ => "\uE968"
    };

    public void Update(Adapter adapter, string name, string kind, string status, string rates)
    {
        var changed = Name != name || Kind != kind || Status != status || Rates != rates ||
            Data.Status != adapter.Status || Data.IsUp != adapter.IsUp;
        Data = adapter;
        Name = name;
        Kind = kind;
        Status = status;
        Rates = rates;
        if (changed) PropertyChanged?.Invoke(this, new(null));
    }
}

internal sealed record Option(string Id, string Label);
internal sealed record MetricRow(string Label, string Value, string Unit);

internal sealed class ActionCommand(Action<object?> action) : ICommand
{
    public event EventHandler? CanExecuteChanged { add { } remove { } }
    public bool CanExecute(object? parameter) => true;
    public void Execute(object? parameter) => action(parameter);
}
