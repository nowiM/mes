using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Dapper;
using FakePlc.Core;

namespace MesServer.Tests.EndToEnd;

/// <summary>실제 ModbusHost(127.0.0.1:15021, 시계 고정 10:00) + 서버(폴링 200ms) + 테스트 DB.</summary>
[Collection("Db")]
public class EndToEndTests : IAsyncLifetime
{
    E2eHarness _h = null!;

    public async Task InitializeAsync() => _h = await E2eHarness.StartAsync();

    public async Task DisposeAsync() => await _h.DisposeAsync();

    [DbFact]
    public async Task Latest_shows_plc_values_after_first_poll()
    {
        await _h.LoginAsync();

        var latest = await _h.WaitForLatestAsync(j => j.GetProperty("commStatus").GetString() == "OK");

        Assert.Equal("1500T", latest.GetProperty("equipmentName").GetString());
        Assert.Equal("NE FR DR INR", latest.GetProperty("currentProductName").GetString());
        Assert.Equal("OK", latest.GetProperty("commStatus").GetString());
    }

    [DbFact]
    public async Task Saving_plan_changes_plc_and_latest_reflects_it()
    {
        await _h.LoginAsync();
        await _h.WaitForLatestAsync(j => j.GetProperty("commStatus").GetString() == "OK");

        var put = await _h.Client.PutAsJsonAsync("/api/plan", new[]
        {
            new { start = "00:00", end = "24:00", productCode = 3, targetQty = 777 },
        });
        Assert.Equal(HttpStatusCode.OK, put.StatusCode);

        var latest = await _h.WaitForLatestAsync(j => j.GetProperty("currentProductName").GetString() == "QX FR DS INR");
        Assert.Equal(777, latest.GetProperty("targetQty").GetInt32());

        // PLC 계획 == production_plan
        var plc = Assert.Single(_h.Engine.Plan);
        Assert.Equal(new PlanRow(0, 1440, 3, 777), plc);
        await using var c = await _h.Db.OpenAsync();
        var row = await c.QuerySingleAsync<(int h, int m, int eh, int em, int code, int qty)>(
            "SELECT start_hour, start_minute, end_hour, end_minute, product_code, target_qty FROM production_plan");
        Assert.Equal((0, 0, 24, 0, 3, 777), row);
    }

    [DbFact]
    public async Task Saving_settings_N2_makes_spm_120_in_latest()
    {
        await _h.LoginAsync();
        await _h.WaitForLatestAsync(j => j.GetProperty("commStatus").GetString() == "OK");

        var put = await _h.Client.PutAsJsonAsync("/api/settings", new { n = 2, m = 5, k = 1, targetSpm = 60 });
        Assert.Equal(HttpStatusCode.OK, put.StatusCode);

        var latest = await _h.WaitForLatestAsync(j => j.GetProperty("currentSpm").GetInt32() == 120);
        Assert.Equal(120, latest.GetProperty("currentSpm").GetInt32());
    }

    [DbFact]
    public async Task Plc_down_for_10_polls_shows_DOWN_then_recovers_and_resyncs()
    {
        await _h.LoginAsync();
        await _h.WaitForLatestAsync(j => j.GetProperty("commStatus").GetString() == "OK");

        // DB에 기본 계획과 다른 계획을 저장
        var put = await _h.Client.PutAsJsonAsync("/api/plan", new[]
        {
            new { start = "00:00", end = "24:00", productCode = 2, targetQty = 4321 },
        });
        Assert.Equal(HttpStatusCode.OK, put.StatusCode);

        _h.StopPlc();
        await _h.WaitForLatestAsync(j => j.GetProperty("commStatus").GetString() == "DOWN");

        // 새 PLC(빈 저장소 → 기본 계획)가 같은 포트에서 다시 켜진다
        _h.StartPlc();
        Assert.NotEqual(4321, _h.Engine.Plan[0].TargetQty);

        await _h.WaitForLatestAsync(j => j.GetProperty("commStatus").GetString() == "OK");
        await E2eHarness.WaitUntilAsync(() => Task.FromResult(
            _h.Engine.Plan.Count == 1 && _h.Engine.Plan[0] == new PlanRow(0, 1440, 2, 4321)));
        Assert.Equal(new PlanRow(0, 1440, 2, 4321), Assert.Single(_h.Engine.Plan));
    }

    [DbFact]
    public async Task Killing_session_row_forces_401()
    {
        await _h.LoginAsync();
        var ok = await _h.Client.GetAsync("/api/equipment/latest");
        Assert.Equal(HttpStatusCode.OK, ok.StatusCode);

        await using (var c = await _h.Db.OpenAsync())
            await c.ExecuteAsync("DELETE FROM user_session");

        var denied = await _h.Client.GetAsync("/api/equipment/latest");
        Assert.Equal(HttpStatusCode.Unauthorized, denied.StatusCode);
    }
}
