using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Markup;
using Microsoft.Win32;

namespace NetPilot.UI;

public partial class EventHistory : UserControl
{
    private MainWindow? host;
    private bool editing;
    private bool en;
    private readonly Dictionary<string,string> known = new();
    private LinkEvent? latest;
    private CancellationTokenSource? query;
    private DateTimeOffset lastRefresh;
    private sealed record Choice(string Id, string Label);
    internal sealed record Row(string Time, string Name, string Description, string Duration);

    public EventHistory()
    {
        InitializeComponent();
        Loaded += (_, _) =>
        {
            host = Window.GetWindow(this) as MainWindow;
            RefreshPreferences();
        };
        Unloaded += (_, _) => query?.Cancel();
        IsVisibleChanged += (_, _) =>
        {
            if (IsVisible && IsLoaded && host != null) RefreshPreferences();
        };
    }

    private string T(string ru, string english) => en ? english : ru;
    private string Alias(string id, string name) => host?.Monitor.Current.Aliases?.GetValueOrDefault(id) ?? name;

    internal void RefreshPreferences()
    {
        if (host == null) return;
        editing = true;
        en = host.Monitor.Current.Language == "en";
        Language = XmlLanguage.GetLanguage(en ? "en-US" : "ru-RU");
        var period = Period.SelectedIndex;
        Period.ItemsSource = new[] { T("Последний час", "Last hour"), T("За 24 часа", "Last 24 hours"),
            T("За 7 дней", "Last 7 days"), T("Вся история", "All history"), T("Выбрать даты", "Date range") };
        Period.SelectedIndex = period < 0 ? 1 : period;
        Start.SelectedDate ??= DateTime.Today;
        End.SelectedDate ??= DateTime.Today;
        StartLabel.Text = T("С даты", "From");
        EndLabel.Text = T("По дату включительно", "Through");
        Refresh.ToolTip = T("Обновить", "Refresh");
        AutomationProperties.SetName(Refresh, Refresh.ToolTip.ToString());
        AutomationProperties.SetName(Connections, T("Подключение", "Connection"));
        AutomationProperties.SetName(Period, T("Период", "Period"));
        SamplesCsv.Content = T("Замеры в CSV", "Export samples");
        EventsCsv.Content = T("События в CSV", "Export events");
        Notice.Text = "";
        if (host.Latest is { } snapshot) Remember(snapshot);
        UpdateChoices();
        editing = false;
        if (IsVisible) Reload();
    }

    internal void OnSnapshot(Dashboard snapshot)
    {
        if (!IsVisible || host == null) return;
        if (Remember(snapshot)) UpdateChoices();
        var newest = snapshot.Events.FirstOrDefault();
        if (query == null && (latest != newest || DateTimeOffset.UtcNow - lastRefresh >= TimeSpan.FromMinutes(1)))
            Reload();
    }

    private bool Remember(Dashboard snapshot)
    {
        bool changed = false;
        foreach (var a in snapshot.Adapters)
        {
            changed |= !known.TryGetValue(a.Id, out var name) || name != a.Name;
            known[a.Id] = a.Name;
        }
        foreach (var e in snapshot.Events) changed |= known.TryAdd(e.Id, e.Name);
        return changed;
    }

    private void UpdateChoices()
    {
        var previous = editing;
        editing = true;
        var id = Connections.SelectedValue as string ?? "";
        var choices = new List<Choice> { new("", T("Все подключения", "All connections")) };
        choices.AddRange(known.Select(p => new Choice(p.Key, Alias(p.Key, p.Value))).OrderBy(c => c.Label));
        Connections.ItemsSource = choices;
        Connections.SelectedValue = id;
        editing = previous;
    }

    private HistoryFilter? Filter()
    {
        if (Period.SelectedIndex == 4 && (Start.SelectedDate == null || End.SelectedDate == null ||
            Start.SelectedDate > End.SelectedDate || End.SelectedDate == DateTime.MaxValue.Date)) return null;
        var now = DateTimeOffset.UtcNow;
        var id = Connections.SelectedValue as string;
        return Range(Period.SelectedIndex, now, Start.SelectedDate ?? DateTime.Today,
            End.SelectedDate ?? DateTime.Today, string.IsNullOrEmpty(id) ? null : id);
    }

    internal static HistoryFilter Range(int period, DateTimeOffset now, DateTime start, DateTime end, string? id) =>
        period switch
        {
            0 => new(now.AddHours(-1), now, id),
            1 => new(now.AddDays(-1), now, id),
            2 => new(now.AddDays(-7), now, id),
            4 => new(start.Date.ToUniversalTime(), end.Date.AddDays(1).ToUniversalTime(), id),
            _ => new(DateTimeOffset.MinValue, now, id)
        };

    private void FilterChanged(object sender, SelectionChangedEventArgs e)
    {
        if (editing || host == null) return;
        Dates.Visibility = Period.SelectedIndex == 4 ? Visibility.Visible : Visibility.Collapsed;
        Notice.Text = "";
        Reload();
    }
    private void ReloadClick(object sender, RoutedEventArgs e) => Reload();

    private async void Reload()
    {
        if (host == null || !IsLoaded || !IsVisible) return;
        query?.Cancel();
        var filter = Filter();
        Exports.IsEnabled = filter != null;
        if (filter == null)
        {
            Rows.ItemsSource = null;
            Summary.Text = T("Проверьте диапазон дат.", "Check the date range.");
            return;
        }
        using var active = CancellationTokenSource.CreateLinkedTokenSource(host.Lifetime);
        query = active;
        latest = host.Latest?.Events.FirstOrDefault();
        lastRefresh = DateTimeOffset.UtcNow;
        try
        {
            var events = await host.Monitor.EventsAsync(filter, active.Token);
            if (active.IsCancellationRequested) return;
            bool changed = false;
            foreach (var entry in events) changed |= known.TryAdd(entry.Id, entry.Name);
            if (changed) UpdateChoices();
            Rows.ItemsSource = events.Select(e => Describe(e, en, Alias(e.Id, e.Name))).ToArray();
            Summary.Text = events.Count == 0 ? T("За этот период событий нет.", "No events in this period.") :
                T($"Показано событий: {events.Count}. Последние 500, местное время. CSV включает весь период.",
                  $"Showing {events.Count} events. Latest 500, local time. CSV includes the entire period.");
        }
        catch (OperationCanceledException) when (active.IsCancellationRequested) { }
        catch (Exception ex) when (ex is System.IO.IOException or UnauthorizedAccessException or ArgumentException)
        {
            if (active.IsCancellationRequested) return;
            Rows.ItemsSource = null;
            Summary.Text = T("Не удалось прочитать историю.", "Could not read history.");
        }
        finally { if (query == active) query = null; }
    }

    internal static Row Describe(LinkEvent e, bool en, string name)
    {
        var text = new UiText(en ? "en" : "ru");
        string description = e.Kind switch
        {
            EventKind.LinkDown => en ? "Link disconnected" : "Соединение прервано",
            EventKind.LinkUp => en ? "Link restored" : "Соединение восстановлено",
            EventKind.AddressChanged => en ? "IP addresses changed" : "Изменились IP-адреса",
            EventKind.Gap => en ? "Observation gap" : "Перерыв в наблюдении",
            _ => (e.Target == null ? "" : e.Target + " · ") + text[e.Status.ToString()]
        };
        var duration = e.Outage is { } d ? $"{(int)d.TotalHours:00}:{d.Minutes:00}:{d.Seconds:00}" : "";
        return new(e.Time.LocalDateTime.ToString(en ? "MMM d HH:mm:ss" : "dd.MM HH:mm:ss", text.Culture),
            name, description, duration);
    }

    internal Task PendingExport { get; private set; } = Task.CompletedTask;

    private void Export(object sender, RoutedEventArgs e)
    {
        if (PendingExport.IsCompleted) PendingExport = ExportAsync(sender == EventsCsv);
    }

    private async Task ExportAsync(bool eventsOnly)
    {
        if (host == null || Filter() is not { } filter) return;
        var dialog = new SaveFileDialog
        {
            Filter = "CSV (*.csv)|*.csv", DefaultExt = ".csv",
            FileName = $"NetPilot-{(eventsOnly ? "events" : "samples")}-{DateTime.Now:yyyy-MM-dd}.csv"
        };
        if (dialog.ShowDialog(host) != true) return;
        SamplesCsv.IsEnabled = EventsCsv.IsEnabled = false;
        var token = host.Lifetime;
        try
        {
            await host.Monitor.ExportAsync(dialog.FileName, filter, eventsOnly, token);
            Notice.Text = T("CSV сохранён.", "CSV exported.");
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception ex) when (ex is System.IO.IOException or UnauthorizedAccessException or ArgumentException)
        {
            Notice.Text = T("Не удалось записать CSV.", "Could not write CSV.");
        }
        finally { SamplesCsv.IsEnabled = EventsCsv.IsEnabled = true; }
    }
}
