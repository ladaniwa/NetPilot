using System.IO;
using NetPilot.UI;
using Xunit;

namespace NetPilot;

public class UiTests
{
    [Theory]
    [InlineData(50, 5, 0, "Стабильно")]
    [InlineData(90, 5, 0, "Высокая задержка")]
    [InlineData(45, 20, 0, "Высокий джиттер")]
    [InlineData(45, 5, 2, "Потери пакетов")]
    public void QualityExplainsTheLimitingMetric(double ping, double jitter, double loss, string reason)
    {
        var vm = new DashboardViewModel(new MonitorService(null!, new History(Path.GetTempPath() + Guid.NewGuid())));
        var adapter = new Adapter("id", "Wi-Fi", "Wi-Fi", "", "", "", true, Reach.Online,
            TimeSpan.FromSeconds(10), 0, 0, 0, 0, ping, jitter, loss, [new(DateTimeOffset.UtcNow, 0, 0)]);
        vm.Update(new([adapter], [], false, false));
        Assert.Equal(reason, vm.Gaming);
        Assert.Equal("Стабильно", vm.Downloads);
        Assert.False(vm.EmptyChart);
        vm.Update(new([adapter with { IsUp = false, Status = Reach.Down, Graph = [] }], [], false, false));
        Assert.True(vm.EmptyChart);
        Assert.Empty(vm.ConnectionSummary);
        Assert.Equal("Нет подключения", vm.ChartMessage);
    }

    [Theory]
    [InlineData("ru", "Настройки")]
    [InlineData("en", "Settings")]
    public void LanguageAndErrors(string language, string settings)
    {
        Assert.Equal(settings, new UiText(language)["Settings"]);
        var vm = new DashboardViewModel(new MonitorService(null!, new History(Path.GetTempPath() + Guid.NewGuid())));
        vm.Update(new([], [], true, true));
        Assert.True(vm.HasWarning);
        Assert.False(vm.HasAdapter);
        Assert.Equal("—", vm.Download);
        vm.OpenSettings.Execute(null);
        Assert.True(vm.ShowSettings);
        vm.EditInterval = "0";
        vm.SaveSettings.Execute(null);
        Assert.True(vm.HasFeedback);
        Assert.True(vm.ShowSettings);
    }

    [Fact]
    public void CorruptPreferencesFallBackAndCanBeReplaced()
    {
        var folder = Directory.CreateTempSubdirectory();
        try
        {
            File.WriteAllText(Path.Combine(folder.FullName,"settings.json"), "{");
            var history = new History(folder.FullName);
            var service = new MonitorService(null!, history);
            Assert.Equal(new Settings(), service.Current);
            var settings = new Settings("en", "Dark", 5, 1);
            history.Save(settings);
            Assert.Equal(settings, history.Load());
        }
        finally { folder.Delete(true); }
    }
}
