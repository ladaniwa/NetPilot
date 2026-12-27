using System.ComponentModel;

namespace NetPilot.UI;

internal sealed class ComparisonCard(string id) : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;
    public string Id { get; } = id;
    public string Name { get; private set; } = "";
    public string Status { get; private set; } = "";
    public bool IsOnline { get; private set; }
    public bool IsDown { get; private set; }
    public IReadOnlyList<PointSample> History { get; private set; } = [];
    public IReadOnlyList<MetricRow> Rates { get; private set; } = [];
    public IReadOnlyList<MetricRow> PrimaryMetrics { get; private set; } = [];
    public IReadOnlyList<MetricRow> Quality { get; private set; } = [];
    public string PrimaryCaption { get; private set; } = "";
    public ProbeCard? Secondary { get; private set; }
    public bool HasSecondary => Secondary is not null;

    public void Update(string name, string status, Adapter? data, IReadOnlyList<MetricRow> rates,
        IReadOnlyList<MetricRow> primary, IReadOnlyList<MetricRow> quality, string primaryCaption,
        ProbeCard? secondary)
    {
        Name = name;
        Status = status;
        IsOnline = data is { IsUp: true, Status: Reach.Online };
        IsDown = data is { IsUp: false };
        History = data?.Graph ?? [];
        Rates = rates;
        PrimaryMetrics = primary;
        Quality = quality;
        PrimaryCaption = primaryCaption;
        Secondary = secondary;
        PropertyChanged?.Invoke(this, new(null));
    }
}

internal sealed record ProbeCard(string Title, string Status, IReadOnlyList<MetricRow> Metrics,
    string Route, string Time);

internal sealed record AdapterVisibility(string Id, string Label, bool IsVisible)
{
    public bool IsVisible { get; set; } = IsVisible;
}
