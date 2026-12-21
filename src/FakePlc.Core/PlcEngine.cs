namespace FakePlc.Core;

public record PlcSettings(ushort N, ushort M, ushort K, ushort TargetSpm)
{
    public static PlcSettings Default => new(1, 5, 1, 60);
}

public record PlcSnapshot(
    ushort Equipment, ushort CurrentProduct, ushort NextProduct, ushort Qty,
    ushort Running, ushort CurrentSpm, ushort TargetSpm, ushort TargetQty);

/// <summary>
/// 가짜 PLC 시뮬레이션(동작 상세 A~C). 스레드 안전하지 않음 — 호스트가 잠금으로 직렬화한다.
/// </summary>
public class PlcEngine
{
    private const ushort EquipmentCode = 1;

    private readonly IClock _clock;
    private readonly DutyCycleClock _duty;
    private IReadOnlyList<PlanRow> _plan = Array.Empty<PlanRow>();
    private bool _waiting;
    private int _currentIndex = -1; // 생산 중인 행, 대기 중이면 대기 대상 행(-1 = 생산 행 없음)
    private int _qty;

    public PlcEngine(IClock clock, IReadOnlyList<PlanRow> plan, PlcSettings settings)
    {
        _clock = clock;
        Settings = settings;
        _duty = new DutyCycleClock(settings.M, settings.K);
        Snapshot = null!;
        StartPlan(plan);
    }

    public PlcSnapshot Snapshot { get; private set; }
    public IReadOnlyList<PlanRow> Plan => _plan;
    public PlcSettings Settings { get; private set; }

    public void Tick()
    {
        // 1. 가동 주기 시계 1초 진행
        _duty.AdvanceSeconds(1);

        // 2. 대기 중이면 시작 시각 확인
        if (_waiting && _currentIndex >= 0)
        {
            var row = _plan[_currentIndex];
            int m = MinuteOfDay();
            if (row.StartMin <= m && m < row.EndMin)
            {
                _waiting = false;
                _qty = 0;
            }
        }

        if (!_waiting)
        {
            // 3. 가동 중이면 +N
            if (_duty.IsRunning) _qty += Settings.N;

            // 4. 목표 이상이면 즉시 다음 생산 행, 수량 0(이월 없음)
            if (_qty >= _plan[_currentIndex].TargetQty)
            {
                _currentIndex = PlanCursor.NextProductionIndex(_plan, _currentIndex);
                _qty = 0;
            }
        }

        // 5. 레지스터 값 갱신
        Refresh();
    }

    public void ApplyPlan(IReadOnlyList<PlanRow> plan) => StartPlan(plan);

    public void ApplySettings(PlcSettings s)
    {
        bool cycleChanged = s.M != Settings.M || s.K != Settings.K;
        Settings = s;
        if (cycleChanged) _duty.Reset(s.M, s.K);
        Refresh();
    }

    /// <summary>FN-PLC-09: 현재 시각이 속한 생산 행에서 바로 시작, 아니면 다음 생산 행을 기다림.</summary>
    private void StartPlan(IReadOnlyList<PlanRow> plan)
    {
        _plan = plan.ToArray();
        _qty = 0;
        int m = MinuteOfDay();
        int i = PlanCursor.FindRowIndexAt(_plan, m);
        if (i >= 0 && _plan[i].IsProduction)
        {
            _waiting = false;
            _currentIndex = i;
        }
        else
        {
            _waiting = true;
            _currentIndex = PlanCursor.NextProductionIndexAfterTime(_plan, m);
        }
        Refresh();
    }

    private int MinuteOfDay()
    {
        var now = _clock.Now;
        return now.Hour * 60 + now.Minute;
    }

    private void Refresh()
    {
        ushort spmTarget = Settings.TargetSpm;
        if (_waiting)
        {
            ushort next = _currentIndex >= 0 ? _plan[_currentIndex].ProductCode : (ushort)0;
            Snapshot = new PlcSnapshot(EquipmentCode, 0, next, 0, 0, 0, spmTarget, 0);
            return;
        }

        var row = _plan[_currentIndex];
        int nextIndex = PlanCursor.NextProductionIndex(_plan, _currentIndex);
        bool running = _duty.IsRunning;
        int spm = running ? Math.Min(Settings.N * 60, ushort.MaxValue) : 0;
        Snapshot = new PlcSnapshot(
            EquipmentCode,
            row.ProductCode,
            _plan[nextIndex].ProductCode,
            (ushort)Math.Min(_qty, ushort.MaxValue),
            (ushort)(running ? 1 : 0),
            (ushort)spm,
            spmTarget,
            row.TargetQty);
    }
}
