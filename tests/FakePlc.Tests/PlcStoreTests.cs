using FakePlc.Core;

namespace FakePlc.Tests;

public class PlcStoreTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "plcstore-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_dir)) Directory.Delete(_dir, true);
    }

    [Fact]
    public void LoadPlan_without_file_returns_default()
    {
        var store = new PlcStore(_dir);
        Assert.Equal(DefaultPlan.Rows, store.LoadPlan());
    }

    [Fact]
    public void SaveThenLoad_plan_roundtrips_including_empty_plan()
    {
        var store = new PlcStore(_dir);
        var rows = new[] { new PlanRow(60, 120, 7, 1234), new PlanRow(120, 180, 0, 0) };
        store.SavePlan(rows);
        Assert.Equal(rows, store.LoadPlan());

        store.SavePlan(Array.Empty<PlanRow>());
        Assert.Empty(store.LoadPlan());
    }

    [Fact]
    public void LoadSettings_without_file_returns_1_5_1_60()
    {
        var s = new PlcStore(_dir).LoadSettings();
        Assert.Equal(new PlcSettings(1, 5, 1, 60), s);
    }

    [Fact]
    public void SaveThenLoad_settings_roundtrips()
    {
        var store = new PlcStore(_dir);
        var s = new PlcSettings(3, 10, 2, 600);
        store.SaveSettings(s);
        Assert.Equal(s, store.LoadSettings());
    }

    [Theory]
    [InlineData("{not json")]
    [InlineData("null")]
    [InlineData("{\"a\":1}")]
    [InlineData("")]
    public void Corrupt_file_falls_back_to_default(string content)
    {
        var store = new PlcStore(_dir);
        File.WriteAllText(Path.Combine(_dir, "plan.json"), content);
        File.WriteAllText(Path.Combine(_dir, "settings.json"), content);
        Assert.Equal(DefaultPlan.Rows, store.LoadPlan());
        Assert.Equal(PlcSettings.Default, store.LoadSettings());
    }
}
