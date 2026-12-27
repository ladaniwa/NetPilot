using System.IO;
using System.Windows;
using System.Windows.Media;
using NetPilot.UI;
using Xunit;

namespace NetPilot;

public class ComparisonTests
{
    [Fact]
    public async Task PinsPersistAndHidingAnAdapterRemovesItsPin()
    {
        var folder = Directory.CreateTempSubdirectory();
        try
        {
            var store = new History(folder.FullName);
            var vm = new DashboardViewModel(new MonitorService(null!, store));
            var now = DateTimeOffset.UtcNow;
            var data = new Dashboard([Example("adsl", now, 2), Example("4g", now, 8), Example("other", now, 12)], [], false, false);
            vm.Update(data);
            await vm.SetPinnedAsync("adsl", true);
            await vm.SetPinnedAsync("4g", true);
            await vm.SetPinnedAsync("other", true);
            Assert.Equal(["adsl", "4g"], store.Load().PinnedIds!);

            vm.Update(data with { Adapters = [data.Adapters[1], data.Adapters[2]] });
            Assert.Equal("adsl", vm.ComparisonCards[0].Name);
            Assert.Equal("Интерфейс не обнаружен", vm.ComparisonCards[0].Status);
            Assert.False(vm.ComparisonCards[0].IsDown);
            vm.Update(data);

            vm.OpenSettings.Execute(null);
            vm.EditAdapterVisibility.Single(item => item.Id == "4g").IsVisible = false;
            vm.EditMinimizeToTray = true;
            vm.EditSecondaryTarget = " 8.8.8.8 ";
            await vm.SaveAsync();
            Assert.Equal(["adsl"], store.Load().PinnedIds!);
            Assert.Equal(["4g"], store.Load().HiddenIds!);
            Assert.Equal("8.8.8.8", store.Load().SecondaryTarget);
            Assert.True(store.Load().MinimizeToTray);
            Assert.Equal(["adsl", "other"], vm.Adapters.Select(item => item.Id).Order(StringComparer.Ordinal));

            var restarted = new DashboardViewModel(new MonitorService(null!, store));
            restarted.Update(data with { Adapters = [data.Adapters[0], data.Adapters[2]] });
            restarted.OpenSettings.Execute(null);
            restarted.EditAdapterVisibility.Single(item => item.Id == "4g").IsVisible = true;
            await restarted.SaveAsync();
            restarted.Update(data);
            Assert.Empty(store.Load().HiddenIds!);
            Assert.Equal(["4g", "adsl", "other"], restarted.Adapters.Select(item => item.Id).Order(StringComparer.Ordinal));
            Assert.Single(restarted.ComparisonCards);
        }
        finally { folder.Delete(true); }
    }

    [Fact]
    public async Task TargetFailureIsSeparateFromLinkDownAndPrimaryQuality()
    {
        var folder = Directory.CreateTempSubdirectory();
        try
        {
            var store = new History(folder.FullName);
            store.Save(new Settings(Language: "en") { SecondaryTarget = "8.8.8.8" });
            var vm = new DashboardViewModel(new MonitorService(null!, store));
            var now = DateTimeOffset.UtcNow;
            var adapter = Example("adsl", now, 2) with
            {
                Secondary = new("8.8.8.8", Reach.Timeout, "source → gateway → target", null, 17, 30, now)
            };
            vm.Update(new([adapter], [], false, false));
            Assert.Equal("Stable", vm.Gaming);
            Assert.False(vm.IsDown);
            Assert.Equal("1.1.1.1 · Target reachable", vm.Status);
            Assert.Equal("Second IPv4 target · 8.8.8.8", vm.Secondary!.Title);
            Assert.Equal("Target timed out", vm.Secondary!.Status);
            Assert.Equal(["—", "17", "30"], vm.Secondary.Metrics.Select(row => row.Value));
            Assert.Equal("source → gateway → target", vm.Secondary.Route);

            vm.Update(new([adapter with { IsUp = false, Status = Reach.Timeout }], [], false, false));
            Assert.True(vm.IsDown);
            Assert.Equal("Link down", vm.Status);
            Assert.Equal("Link down", vm.Secondary!.Status);
            Assert.All(vm.Secondary.Metrics, row => Assert.Equal("—", row.Value));

            vm.OpenSettings.Execute(null);
            vm.EditSecondaryTarget = "1.1.1.1";
            await vm.SaveAsync();
            Assert.True(vm.ShowSettings);
            Assert.Equal("8.8.8.8", store.Load().SecondaryTarget);

            vm.EditSecondaryTarget = "9.9.9.9";
            await vm.SaveAsync();
            vm.Update(new([adapter], [], false, false));
            Assert.Equal("Waiting for data", vm.Secondary!.Status);
            Assert.All(vm.Secondary.Metrics, row => Assert.Equal("—", row.Value));
        }
        finally { folder.Delete(true); }
    }

    [Fact]
    public async Task ComparisonRendersTwoChartsUsingTheSameTimelineAtMinimumWidth()
    {
        var result = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            try
            {
                ExerciseComparisonWindow();
                result.SetResult();
            }
            catch (Exception ex) { result.SetException(ex); }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        await result.Task.WaitAsync(TimeSpan.FromSeconds(20));
    }

    private static void ExerciseComparisonWindow()
    {
        var folder = Directory.CreateTempSubdirectory();
        try
        {
            var store = new History(folder.FullName);
            store.Save(new Settings { PinnedIds = ["adsl", "4g"], SecondaryTarget = "8.8.8.8" });
            var window = new MainWindow(new MonitorService(null!, store));
            var model = (DashboardViewModel)window.DataContext;
            var now = DateTimeOffset.UtcNow;
            var first = Example("adsl", now, 2);
            var second = Example("4g", now, 8) with { Graph = [new(now.AddMinutes(-2), 200, 0), new(now, 8, 0)] };
            model.Update(new([first, second], [], false, false));
            window.ComparisonTab.IsSelected = true;
            var size = new Size(window.MinWidth, window.MinHeight);
            window.Shell.Measure(size);
            window.Shell.Arrange(new Rect(size));
            window.Shell.UpdateLayout();

            var charts = Controls<TrafficChart>(window.Shell).Where(chart => chart != window.Graph).ToArray();
            Assert.Equal(2, charts.Length);
            Assert.All(charts, chart =>
            {
                Assert.Same(model.ComparisonTimeline, chart.Timeline);
                Assert.Equal(TimeSpan.FromMinutes(1), chart.Timeline!.End - chart.Timeline.Start);
                Assert.Equal(10d, chart.Timeline.Maximum);
                Assert.True(chart.ActualWidth > 100);
            });
            Assert.Equal(model.ComparisonCards[0].History, charts[0].Samples);
            Assert.Equal(model.ComparisonCards[1].History, charts[1].Samples);
            window.Close();
        }
        finally { folder.Delete(true); }
    }

    private static IEnumerable<T> Controls<T>(DependencyObject root) where T : DependencyObject
    {
        if (root is T control) yield return control;
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
            foreach (var child in Controls<T>(VisualTreeHelper.GetChild(root, i))) yield return child;
    }

    private static Adapter Example(string id, DateTimeOffset now, double rate) =>
        new(id, id, "Ethernet", "", "", "", true, Reach.Online, TimeSpan.Zero, 0, 0,
            rate, 0, 21, 3, 0, [new(now, rate, 0)]) { PrimaryTime = now };
}
