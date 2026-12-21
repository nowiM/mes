using FakePlc.Core;

namespace FakePlc.Tests;

public class PlcEngineTests
{
    // 가동 구간이 하루 종일 이어지도록 M을 크게 둔 설정(비가동 영향 없이 목표 도달 시험용)
    private static PlcSettings AlwaysRun(ushort n) => new(n, 1440, 1, 60);

    private static void TickTimes(PlcEngine e, int count)
    {
        for (int i = 0; i < count; i++) e.Tick();
    }

    [Fact]
    public void Start_10_00_begins_row0_immediately()
    {
        var e = new PlcEngine(FakeClock.At(10, 0), DefaultPlan.Rows, PlcSettings.Default);
        var s = e.Snapshot;
        Assert.Equal(1, s.Equipment);
        Assert.Equal(1, s.CurrentProduct);
        Assert.Equal(2, s.NextProduct);
        Assert.Equal(0, s.Qty);
        Assert.Equal(5000, s.TargetQty);
        Assert.Equal(1, s.Running);
        Assert.Equal(60, s.CurrentSpm);
        Assert.Equal(60, s.TargetSpm);
    }

    [Fact]
    public void Start_12_30_waits_then_starts_code2_at_13_00()
    {
        var clock = FakeClock.At(12, 30);
        var e = new PlcEngine(clock, DefaultPlan.Rows, PlcSettings.Default);
        var s = e.Snapshot;
        Assert.Equal(0, s.CurrentProduct);
        Assert.Equal(2, s.NextProduct);
        Assert.Equal(0, s.Qty);
        Assert.Equal(0, s.TargetQty);
        Assert.Equal(0, s.Running);
        Assert.Equal(0, s.CurrentSpm);

        e.Tick(); // 12:30 그대로 → 계속 대기
        Assert.Equal(0, e.Snapshot.CurrentProduct);
        Assert.Equal(0, e.Snapshot.Qty);
        Assert.Equal(0, e.Snapshot.Running);

        clock.Set(13, 0);
        e.Tick();
        s = e.Snapshot;
        Assert.Equal(2, s.CurrentProduct);
        Assert.Equal(3, s.NextProduct);
        Assert.Equal(6000, s.TargetQty);
        Assert.Equal(1, s.Running);
        Assert.Equal(60, s.CurrentSpm);
        Assert.Equal(1, s.Qty); // 대기 종료 틱도 3번(+N)까지 이어서 수행
    }

    [Fact]
    public void Start_02_00_begins_code4_next_code1()
    {
        var e = new PlcEngine(FakeClock.At(2, 0), DefaultPlan.Rows, PlcSettings.Default);
        var s = e.Snapshot;
        Assert.Equal(4, s.CurrentProduct);
        Assert.Equal(1, s.NextProduct);
        Assert.Equal(0, s.Qty);
        Assert.Equal(20000, s.TargetQty);
        Assert.Equal(1, s.Running);
    }

    [Fact]
    public void Reaching_target_switches_immediately_and_skips_lunch()
    {
        var e = new PlcEngine(FakeClock.At(10, 30), DefaultPlan.Rows, AlwaysRun(1000));
        TickTimes(e, 4);
        Assert.Equal(1, e.Snapshot.CurrentProduct);
        Assert.Equal(4000, e.Snapshot.Qty);

        e.Tick(); // 5,000 도달
        var s = e.Snapshot;
        Assert.Equal(2, s.CurrentProduct);
        Assert.Equal(3, s.NextProduct);
        Assert.Equal(0, s.Qty);
        Assert.Equal(6000, s.TargetQty);
        Assert.Equal(1, s.Running);
    }

    [Fact]
    public void Last_row_wraps_to_first_row()
    {
        var e = new PlcEngine(FakeClock.At(2, 0), DefaultPlan.Rows, AlwaysRun(1000));
        TickTimes(e, 20); // 코드 4가 20,000 도달
        var s = e.Snapshot;
        Assert.Equal(1, s.CurrentProduct);
        Assert.Equal(2, s.NextProduct);
        Assert.Equal(0, s.Qty);
        Assert.Equal(5000, s.TargetQty);
    }

    [Fact]
    public void Single_production_row_repeats_itself()
    {
        var plan = new[] { new PlanRow(9 * 60, 12 * 60, 1, 5000) };
        var e = new PlcEngine(FakeClock.At(10, 0), plan, AlwaysRun(1000));
        Assert.Equal(1, e.Snapshot.CurrentProduct);
        Assert.Equal(1, e.Snapshot.NextProduct);

        TickTimes(e, 5);
        var s = e.Snapshot;
        Assert.Equal(1, s.CurrentProduct);
        Assert.Equal(1, s.NextProduct);
        Assert.Equal(0, s.Qty);
        Assert.Equal(5000, s.TargetQty);

        e.Tick();
        Assert.Equal(1000, e.Snapshot.Qty);
    }

    public static IEnumerable<object[]> NoProductionPlans() => new[]
    {
        new object[] { Array.Empty<PlanRow>() },
        new object[] { new[] { new PlanRow(0, 12 * 60, 0, 0), new PlanRow(12 * 60, 24 * 60, 0, 0) } },
    };

    [Theory]
    [MemberData(nameof(NoProductionPlans))]
    public void No_production_rows_keeps_zero_and_stopped(PlanRow[] plan)
    {
        var clock = FakeClock.At(10, 0);
        var e = new PlcEngine(clock, plan, PlcSettings.Default);
        AssertIdle(e.Snapshot);

        TickTimes(e, 3);
        clock.Set(13, 0);
        e.Tick();
        AssertIdle(e.Snapshot);

        static void AssertIdle(PlcSnapshot s)
        {
            Assert.Equal(1, s.Equipment);
            Assert.Equal(0, s.CurrentProduct);
            Assert.Equal(0, s.NextProduct);
            Assert.Equal(0, s.Qty);
            Assert.Equal(0, s.Running);
            Assert.Equal(0, s.CurrentSpm);
            Assert.Equal(0, s.TargetQty);
        }
    }

    [Fact]
    public void Apply_plan_restarts_from_current_time_row_with_qty0()
    {
        var clock = FakeClock.At(10, 0);
        var e = new PlcEngine(clock, DefaultPlan.Rows, PlcSettings.Default);
        TickTimes(e, 10);
        Assert.Equal(10, e.Snapshot.Qty);

        clock.Set(13, 20);
        e.ApplyPlan(DefaultPlan.Rows);
        var s = e.Snapshot;
        Assert.Equal(2, s.CurrentProduct);
        Assert.Equal(3, s.NextProduct);
        Assert.Equal(0, s.Qty);
        Assert.Equal(6000, s.TargetQty);
        Assert.Equal(1, s.Running);
        Assert.Equal(DefaultPlan.Rows, e.Plan);
    }

    [Fact]
    public void Apply_plan_in_non_production_row_waits()
    {
        var clock = FakeClock.At(10, 0);
        var e = new PlcEngine(clock, DefaultPlan.Rows, PlcSettings.Default);
        TickTimes(e, 10);

        clock.Set(12, 10);
        e.ApplyPlan(DefaultPlan.Rows);
        var s = e.Snapshot;
        Assert.Equal(0, s.CurrentProduct);
        Assert.Equal(2, s.NextProduct);
        Assert.Equal(0, s.Qty);
        Assert.Equal(0, s.TargetQty);
        Assert.Equal(0, s.Running);
    }

    [Fact]
    public void Stop_phase_freezes_qty_and_spm0()
    {
        var e = new PlcEngine(FakeClock.At(10, 0), DefaultPlan.Rows, PlcSettings.Default); // M=5, K=1
        TickTimes(e, 299);
        Assert.Equal(299, e.Snapshot.Qty);
        Assert.Equal(1, e.Snapshot.Running);

        e.Tick(); // 300초: 비가동 구간 진입
        Assert.Equal(299, e.Snapshot.Qty);
        Assert.Equal(0, e.Snapshot.Running);
        Assert.Equal(0, e.Snapshot.CurrentSpm);
        Assert.Equal(60, e.Snapshot.TargetSpm);

        TickTimes(e, 59); // 359초까지 비가동
        Assert.Equal(299, e.Snapshot.Qty);
        Assert.Equal(0, e.Snapshot.Running);
        Assert.Equal(0, e.Snapshot.CurrentSpm);

        e.Tick(); // 360초: 가동 재개
        Assert.Equal(300, e.Snapshot.Qty);
        Assert.Equal(1, e.Snapshot.Running);
        Assert.Equal(60, e.Snapshot.CurrentSpm);
    }

    [Fact]
    public void Changing_N_applies_next_second_without_resetting_qty()
    {
        var e = new PlcEngine(FakeClock.At(10, 0), DefaultPlan.Rows, PlcSettings.Default);
        TickTimes(e, 10);
        Assert.Equal(10, e.Snapshot.Qty);

        e.ApplySettings(PlcSettings.Default with { N = 2 });
        Assert.Equal(10, e.Snapshot.Qty);
        Assert.Equal(120, e.Snapshot.CurrentSpm);
        Assert.Equal(2, e.Settings.N);

        e.Tick();
        Assert.Equal(12, e.Snapshot.Qty);
        Assert.Equal(120, e.Snapshot.CurrentSpm);
    }

    [Fact]
    public void Changing_target_spm_applies_immediately()
    {
        var e = new PlcEngine(FakeClock.At(10, 0), DefaultPlan.Rows, PlcSettings.Default);
        e.ApplySettings(PlcSettings.Default with { TargetSpm = 90 });
        Assert.Equal(90, e.Snapshot.TargetSpm);
    }

    [Fact]
    public void Changing_M_or_K_resets_duty_cycle()
    {
        var e = new PlcEngine(FakeClock.At(10, 0), DefaultPlan.Rows, PlcSettings.Default);
        TickTimes(e, 300);
        Assert.Equal(0, e.Snapshot.Running);
        Assert.Equal(299, e.Snapshot.Qty);

        e.ApplySettings(PlcSettings.Default with { K = 2 });
        Assert.Equal(1, e.Snapshot.Running);
        Assert.Equal(299, e.Snapshot.Qty);
        e.Tick();
        Assert.Equal(300, e.Snapshot.Qty);

        TickTimes(e, 299); // 리셋 후 300초 → 비가동
        Assert.Equal(0, e.Snapshot.Running);
        e.ApplySettings(e.Settings with { M = 6 });
        Assert.Equal(1, e.Snapshot.Running);
    }

    [Fact]
    public void Changing_only_N_keeps_duty_cycle_position()
    {
        var e = new PlcEngine(FakeClock.At(10, 0), DefaultPlan.Rows, PlcSettings.Default);
        TickTimes(e, 300);
        Assert.Equal(0, e.Snapshot.Running);

        e.ApplySettings(PlcSettings.Default with { N = 3 });
        Assert.Equal(0, e.Snapshot.Running);
    }

    [Fact]
    public void Duty_clock_keeps_running_while_waiting()
    {
        var clock = FakeClock.At(12, 30);
        var settings = new PlcSettings(1, 20, 20, 60); // 가동 20분, 비가동 20분
        var e = new PlcEngine(clock, DefaultPlan.Rows, settings);
        TickTimes(e, 1800); // 대기 30분
        Assert.Equal(0, e.Snapshot.CurrentProduct);

        clock.Set(13, 0);
        e.Tick(); // 1801초: 주기 시계는 비가동 구간(20~40분)
        var s = e.Snapshot;
        Assert.Equal(2, s.CurrentProduct);
        Assert.Equal(6000, s.TargetQty);
        Assert.Equal(0, s.Running);
        Assert.Equal(0, s.Qty);
        Assert.Equal(0, s.CurrentSpm);
    }

    [Fact]
    public void Apply_plan_does_not_reset_duty_clock()
    {
        var clock = FakeClock.At(10, 0);
        var e = new PlcEngine(clock, DefaultPlan.Rows, PlcSettings.Default);
        TickTimes(e, 300);
        Assert.Equal(0, e.Snapshot.Running);

        clock.Set(13, 20);
        e.ApplyPlan(DefaultPlan.Rows);
        Assert.Equal(2, e.Snapshot.CurrentProduct);
        Assert.Equal(0, e.Snapshot.Running);
    }

    [Fact]
    public void Overshoot_does_not_carry_over_and_stays_within_16bit()
    {
        var e = new PlcEngine(FakeClock.At(10, 0), DefaultPlan.Rows, AlwaysRun(100));
        TickTimes(e, 47);
        Assert.Equal(4700, e.Snapshot.Qty); // 남은 300

        e.ApplySettings(AlwaysRun(1000));
        e.Tick();
        var s = e.Snapshot;
        Assert.Equal(2, s.CurrentProduct);
        Assert.Equal(0, s.Qty);
        Assert.Equal(6000, s.TargetQty);
        Assert.Equal(60000, s.CurrentSpm);

        // 큰 N에서도 어떤 레지스터 값도 65,535를 넘지 않음(ushort 캐스팅 전 클램프)
        var big = new PlcEngine(FakeClock.At(10, 0), DefaultPlan.Rows, new PlcSettings(65535, 1440, 1, 60000));
        Assert.Equal(65535, big.Snapshot.CurrentSpm);
        for (int i = 0; i < 10; i++)
        {
            big.Tick();
            var b = big.Snapshot;
            Assert.Equal(0, b.Qty);
            Assert.Equal(65535, b.CurrentSpm);
            Assert.InRange((int)b.TargetQty, 0, 65535);
        }
    }
}
