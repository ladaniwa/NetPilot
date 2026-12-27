namespace NetPilot.UI;

public sealed record ComparisonTimeline(DateTimeOffset End, double Maximum)
{
    public const int DurationSeconds = 60;
    public DateTimeOffset Start => End.AddSeconds(-DurationSeconds);

    internal static ComparisonTimeline Create(DateTimeOffset end, IEnumerable<PointSample> samples)
    {
        var start = end.AddSeconds(-DurationSeconds);
        var peak = samples.Where(sample => sample.Time >= start && sample.Time <= end)
            .SelectMany(sample => new[] { sample.DownMbps, sample.UpMbps })
            .Where(value => value is double number && double.IsFinite(number) && number >= 0)
            .Select(value => value!.Value).DefaultIfEmpty(0).Max();
        if (peak <= 0) return new(end, 1);
        var power = Math.Pow(10, Math.Floor(Math.Log10(Math.Max(.01, peak))));
        var normalized = peak / power;
        return new(end, (normalized <= 1 ? 1 : normalized <= 2 ? 2 : normalized <= 5 ? 5 : 10) * power);
    }
}
