using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

// Run from the repository root: dotnet run --project tools/Icon
if (!File.Exists("App/App.csproj")) throw new InvalidOperationException("Run from the NetPilot root.");

int[] sizes = [16, 20, 24, 32, 40, 48, 64, 96, 128, 256];
var frames = sizes.Select(Render).ToArray();
File.WriteAllBytes("App/Mark.png", frames[^1]);
using var ico = new BinaryWriter(File.Create("App/NetPilot.ico"));
ico.Write((ushort)0);
ico.Write((ushort)1);
ico.Write((ushort)sizes.Length);
int offset = 6 + 16 * sizes.Length;
for (int i = 0; i < sizes.Length; i++)
{
    // A zero width/height in the ICO directory represents 256 px.
    ico.Write((byte)sizes[i]);
    ico.Write((byte)sizes[i]);
    ico.Write((ushort)0);
    ico.Write((ushort)1);
    ico.Write((ushort)32);
    ico.Write(frames[i].Length);
    ico.Write(offset);
    offset += frames[i].Length;
}
foreach (var frame in frames) ico.Write(frame);

static byte[] Render(int size)
{
    var visual = new DrawingVisual();
    using (var dc = visual.RenderOpen())
    {
        dc.PushTransform(new ScaleTransform(size / 64d, size / 64d));
        DrawMark(dc, size);
        dc.Pop();
    }
    var bmp = new RenderTargetBitmap(size, size, 96, 96, PixelFormats.Pbgra32);
    bmp.Render(visual);
    var png = new PngBitmapEncoder();
    png.Frames.Add(BitmapFrame.Create(bmp));
    using var stream = new MemoryStream();
    png.Save(stream);
    return stream.ToArray();
}

static void DrawMark(DrawingContext dc, int size)
{
    static Color C(string hex) => (Color)ColorConverter.ConvertFromString(hex);
    var compact = size <= 24;
    var tile = new LinearGradientBrush(C("#145CB3"), C("#081C4C"), 62);
    tile.GradientStops.Add(new(C("#103782"), .52));
    var edge = new LinearGradientBrush(C("#508CDA"), C("#123572"), 85);
    dc.DrawRoundedRectangle(tile, new Pen(edge, 1), new Rect(1, 1, 62, 62), 15, 15);

    // Two independent traces with rounded sample markers, like the traffic chart.
    var download = new LinearGradientBrush(C("#359BFF"), C("#78F3FF"), 0);
    var upload = new LinearGradientBrush(C("#FFCA63"), C("#FF8145"), 0);
    Trace(compact ? "M9,30 L15,30 C21,30 21,13 26,13 C31,13 31,32 36,32 C41,32 41,21 47,21 L52,21" :
        "M9,32 L15,32 C21,32 21,15 26,15 C31,15 31,35 36,35 C41,35 41,23 47,23 L52,23",
        download, new Point(52, compact ? 21 : 23), compact ? 6 : 5.4);
    Trace(compact ? "M12,47 L18,47 C23,47 23,42 27,42 C31,42 32,49 37,49 C42,49 43,44 48,44 L55,44" :
        "M12,46 L17,46 C22,46 23,40 27,40 C31,40 32,47 37,47 C42,47 43,42 48,42 L55,42",
        upload, new Point(12, compact ? 47 : 46), compact ? 6 : 5.4);

    void Trace(string path, LinearGradientBrush brush, Point sample, double thickness)
    {
        var pen = new Pen(brush, thickness) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
        var curve = Geometry.Parse(path);
        var radius = compact ? 5.4 : 5.3;
        dc.PushTransform(new TranslateTransform(0, compact ? 0 : 1.6));
        var shade = new SolidColorBrush(C("#35011036"));
        dc.DrawGeometry(null, new Pen(shade, thickness) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }, curve);
        dc.DrawEllipse(shade, null, sample, radius, radius);
        dc.Pop();
        dc.DrawGeometry(null, pen, curve);
        dc.DrawEllipse(new SolidColorBrush(brush.GradientStops[brush == download ? 1 : 0].Color), null, sample, radius, radius);
        if (!compact) dc.DrawEllipse(Brushes.White, null, sample, 2.2, 2.2);
    }
}
