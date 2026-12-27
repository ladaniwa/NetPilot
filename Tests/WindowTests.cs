using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using NetPilot.UI;
using Xunit;

namespace NetPilot;

public class WindowTests
{
    [Theory]
    [InlineData("ru", "Dark")]
    [InlineData("en", "Light")]
    public async Task SettingsKeepNavigationActive(string language, string theme)
    {
        var result = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            try
            {
                ExerciseWindow(language, theme);
                result.SetResult();
            }
            catch (Exception ex) { result.SetException(ex); }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        await result.Task.WaitAsync(TimeSpan.FromSeconds(20));
    }

    static void ExerciseWindow(string language, string theme)
    {
        var dir = Directory.CreateTempSubdirectory();
        try
        {
            var store = new History(dir.FullName);
            store.Save(new Settings(language, theme) { PinnedIds = ["1", "2"] });
            var window = new MainWindow(new MonitorService(null!, store));
            var model = (DashboardViewModel)window.DataContext;
            model.Update(new([Example("1", "ADSL", "Ethernet", 31), Example("2", "4G", "Wi-Fi", 65)], [], false, false));
            var shell = window.Shell;
            void Layout()
            {
                var size = new Size(1120, 748);
                shell.Measure(size);
                shell.Arrange(new Rect(size));
                shell.UpdateLayout();
            }

            Layout();
            Assert.Equal(2, window.AdapterList.Items.Count);
            Assert.True(window.AdapterList.IsEnabled);
            Capture(window, language, "overview");
            model.OpenSettings.Execute(null);
            Layout();
            Assert.Equal(Visibility.Visible, window.PreferencesPage.Visibility);
            Assert.Equal(Visibility.Collapsed, window.DashboardPage.Visibility);
            Assert.True(window.AdapterList.IsEnabled);
            Assert.Equal(Colors.Transparent, ((SolidColorBrush)window.AdapterList.Background).Color);
            Capture(window, language, "settings");
            model.CloseSettings.Execute(null);
            Layout();
            Assert.Equal(Visibility.Visible, window.DashboardPage.Visibility);
            Assert.Equal("ADSL", model.ActiveName);
            window.ComparisonTab.IsSelected = true;
            Layout();
            Assert.Equal(2, model.ComparisonCards.Count);
            Capture(window, language, "comparison");
            shell.Measure(new Size(780, 520));
            shell.Arrange(new Rect(0, 0, 780, 520));
            shell.UpdateLayout();
            Assert.True(window.ComparisonTab.IsSelected);
            window.Close();
        }
        finally { dir.Delete(true); }
    }

    static Adapter Example(string id, string name, string kind, double ping)
    {
        var now = DateTimeOffset.UtcNow;
        double[] rates = [1,1.2,2.4,2.1,1.4,1.8,4.9,5.8,5.1,6.2,6,5.8,2.8,1.6,1,1.2,1.9,3.3,3.7,3.6,2.9,4.3,4.7,6.1,5.8,6.9,6.6,6.3,5.9,6.4,6.25];
        var graph = rates.Select((v, i) => new PointSample(now.AddSeconds(2*i-60),
            id == "1" ? v : Math.Round(v * (4.8 + 1.4 * Math.Cos(i)), 2),
            id == "1" ? .45+.21*Math.Sin(i)+.07*(i%3) : 3 + 2*Math.Sin(i/2d))).ToArray();
        return new(id, name, kind, "", "", "", true, Reach.Online, TimeSpan.FromMinutes(83),
            1_000_000, 500_000, graph[^1].DownMbps, graph[^1].UpMbps, ping,
            id == "1" ? 3.4 : 19, id == "1" ? 0 : 5, graph);
    }

    // Set NETPILOT_SCREENSHOTS to an existing directory to refresh the documentation.
    static void Capture(MainWindow window, string language, string page)
    {
        if (Environment.GetEnvironmentVariable("NETPILOT_SCREENSHOTS") is not { Length: > 0 } folder) return;
        var root = window.Shell;
        var bitmap = new RenderTargetBitmap((int)root.ActualWidth, (int)root.ActualHeight, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(root);
        var png = new PngBitmapEncoder();
        png.Frames.Add(BitmapFrame.Create(bitmap));
        using var output = File.Create(Path.Combine(folder, $"{page}.{language}.png"));
        png.Save(output);
    }
}
