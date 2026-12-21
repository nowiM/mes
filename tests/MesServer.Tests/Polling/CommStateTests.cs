using MesServer.Plc;
using MesServer.Polling;

namespace MesServer.Tests.Polling;

public class CommStateTests
{
    static readonly PlcReading R = new(1, 1, 2, 120, true, 60, 60, 5000);
    static readonly DateTime T = new(2026, 12, 21, 10, 0, 10);

    [Fact]
    public void Initially_down()
    {
        var s = new CommState();
        Assert.True(s.IsDown);
        Assert.Equal(0, s.ConsecutiveFailures);
        Assert.Null(s.LastReading);
        Assert.Null(s.LastReceivedAt);
    }

    [Fact]
    public void Nine_failures_then_still_down_after_success_becomes_up()
    {
        var s = new CommState();
        for (int i = 0; i < 9; i++) s.OnFailure();
        Assert.True(s.IsDown); // 시작 후 첫 수신 전은 끊김
        Assert.Equal(9, s.ConsecutiveFailures);

        Assert.True(s.OnSuccess(R, T)); // 시작 후 첫 성공 = 끊김→정상
        Assert.False(s.IsDown);
        Assert.Equal(R, s.LastReading);
        Assert.Equal(T, s.LastReceivedAt);
    }

    [Fact]
    public void Ten_consecutive_failures_marks_down_and_success_recovers_and_signals_resync()
    {
        var s = new CommState();
        s.OnSuccess(R, T);
        for (int i = 0; i < 9; i++) s.OnFailure();
        Assert.False(s.IsDown); // 정상 상태에서 9회 실패는 정상 유지
        s.OnFailure();
        Assert.True(s.IsDown); // 10회째에 끊김
        Assert.Equal(10, s.ConsecutiveFailures);

        var later = T.AddMinutes(2);
        Assert.True(s.OnSuccess(R with { Qty = 130 }, later));
        Assert.False(s.IsDown);
        Assert.Equal(130, s.LastReading!.Qty);
        Assert.Equal(later, s.LastReceivedAt);
        Assert.False(s.OnSuccess(R, later)); // 정상→정상은 재전송 신호 아님
    }

    [Fact]
    public void Failure_count_resets_on_success()
    {
        var s = new CommState();
        s.OnSuccess(R, T);
        for (int i = 0; i < 5; i++) s.OnFailure();
        Assert.False(s.OnSuccess(R, T));
        Assert.Equal(0, s.ConsecutiveFailures);
        for (int i = 0; i < 9; i++) s.OnFailure();
        Assert.False(s.IsDown);
    }

    [Fact]
    public void Snapshot_reflects_state_consistently()
    {
        var s = new CommState();
        var a = s.Snapshot();
        Assert.True(a.IsDown);
        Assert.Null(a.LastReading);
        Assert.Null(a.LastReceivedAt);

        s.OnSuccess(R, T);
        var b = s.Snapshot();
        Assert.False(b.IsDown);
        Assert.Equal(R, b.LastReading);
        Assert.Equal(T, b.LastReceivedAt);
    }
}
