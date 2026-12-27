using System.Globalization;
using System.Windows;
using System.Windows.Media;

namespace NetPilot.UI;

public sealed class TrafficChart : FrameworkElement
{
    public static readonly DependencyProperty SamplesProperty = DependencyProperty.Register(
        nameof(Samples), typeof(IReadOnlyList<PointSample>), typeof(TrafficChart),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty UnitProperty = DependencyProperty.Register(
        nameof(Unit), typeof(string), typeof(TrafficChart),
        new FrameworkPropertyMetadata("Mbps", FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty CultureProperty = DependencyProperty.Register(
        nameof(Culture), typeof(CultureInfo), typeof(TrafficChart),
        new FrameworkPropertyMetadata(CultureInfo.InvariantCulture, FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty TimelineProperty = DependencyProperty.Register(
        nameof(Timeline), typeof(ComparisonTimeline), typeof(TrafficChart),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public IReadOnlyList<PointSample>? Samples
    {
        get => (IReadOnlyList<PointSample>?)GetValue(SamplesProperty);
        set => SetValue(SamplesProperty, value);
    }

    public string Unit { get => (string)GetValue(UnitProperty); set => SetValue(UnitProperty, value); }
    public CultureInfo Culture { get => (CultureInfo)GetValue(CultureProperty); set => SetValue(CultureProperty, value); }
    public ComparisonTimeline? Timeline
    {
        get => (ComparisonTimeline?)GetValue(TimelineProperty);
        set => SetValue(TimelineProperty, value);
    }

    protected override void OnRender(DrawingContext drawing)
    {
        base.OnRender(drawing);
        var timeline = Timeline ?? ComparisonTimeline.Create(DateTimeOffset.UtcNow, Samples ?? []);
        var now = timeline.End;
        var start = timeline.Start;
        var points = Samples?.Where(sample => sample.Time >= start && sample.Time <= now).OrderBy(sample => sample.Time).ToArray() ?? [];
        var maximum = timeline.Maximum;
        var width = Math.Max(0, ActualWidth - 6);
        var height = Math.Max(0, ActualHeight - 17);
        var gridPen = new Pen(ResourceBrush("Stroke"), 1);
        var dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        for (var row = 0; row <= 4; row++)
        {
            var y = 14 + height * row / 4;
            var label = (maximum * (4 - row) / 4).ToString("0.####", Culture) + (row == 0 ? " " + Unit : "");
            drawing.DrawLine(gridPen, new Point(0, y), new Point(width, y));
            drawing.DrawText(new FormattedText(label, Culture, FlowDirection.LeftToRight,
                new Typeface("Segoe UI"), 10, ResourceBrush("Muted"), dpi), new Point(0, y - 15));
        }

        drawing.PushClip(new RectangleGeometry(new Rect(0, 9, ActualWidth, Math.Max(0, ActualHeight - 9))));
        DrawSeries(sample => sample.DownMbps, "DownloadColor");
        DrawSeries(sample => sample.UpMbps, "UploadColor");
        drawing.Pop();

        void DrawSeries(Func<PointSample, double?> value, string brushKey)
        {
            var brush = ResourceBrush(brushKey);
            var pen = new Pen(brush, 2);
            var color = ((SolidColorBrush)brush).Color;
            var fill = new LinearGradientBrush(Color.FromArgb(65, color.R, color.G, color.B),
                Color.FromArgb(2, color.R, color.G, color.B), 90);
            var run = new List<Point>();
            void PaintRun()
            {
                if (run.Count == 0) return;
                if (run.Count > 1)
                {
                    var area = new StreamGeometry();
                    using (var context = area.Open())
                    {
                        context.BeginFigure(new Point(run[0].X, height + 14), true, true);
                        context.PolyLineTo(run, false, false);
                        context.LineTo(new Point(run[^1].X, height + 14), false, false);
                    }
                    drawing.DrawGeometry(fill, null, area);
                    for (int i = 1; i < run.Count; i++) drawing.DrawLine(pen, run[i-1], run[i]);
                }
                drawing.DrawEllipse(brush, null, run[^1], 3, 3);
                run.Clear();
            }
            DateTimeOffset? previousTime = null;
            var positiveGaps = points.Zip(points.Skip(1), (left, right) => (right.Time - left.Time).TotalSeconds)
                .Where(gap => gap > 0).Order().ToArray();
            var gapLimit = positiveGaps.Length == 0 ? 3 : Math.Max(3, positiveGaps[positiveGaps.Length / 2] * 2.2);
            foreach (var sample in points)
            {
                if (value(sample) is not double current || !double.IsFinite(current) || current < 0)
                {
                    PaintRun();
                    previousTime = null;
                    continue;
                }

                var point = new Point((sample.Time - start).TotalSeconds * width / ComparisonTimeline.DurationSeconds,
                    14 + height * (1 - current / maximum));
                if (previousTime is { } time && (sample.Time - time).TotalSeconds > gapLimit) PaintRun();
                run.Add(point);
                previousTime = sample.Time;
            }
            PaintRun();
        }
    }

    private Brush ResourceBrush(string key) => (Brush)FindResource(key);

}
