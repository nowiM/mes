using MesServer.Plc;

namespace MesServer.Polling;

/// <summary>
/// PLC 통신 상태(싱글톤, 폴링 워커와 API 요청 스레드가 공유). 연속 10회 실패면 끊김,
/// 서버 시작 직후 첫 수신 전도 끊김. 한 번 성공하면 정상.
/// </summary>
public record CommSnapshot(bool IsDown, PlcReading? LastReading, DateTime? LastReceivedAt);

public class CommState
{
    public const int DownThreshold = 10;

    private readonly object _gate = new();
    private bool _isDown = true;
    private int _failures;
    private PlcReading? _lastReading;
    private DateTime? _lastReceivedAt;

    public bool IsDown { get { lock (_gate) return _isDown; } }
    public int ConsecutiveFailures { get { lock (_gate) return _failures; } }
    public PlcReading? LastReading { get { lock (_gate) return _lastReading; } }
    public DateTime? LastReceivedAt { get { lock (_gate) return _lastReceivedAt; } }

    /// <summary>세 값을 하나의 잠금 안에서 읽어 서로 어긋나지 않게 돌려준다.</summary>
    public CommSnapshot Snapshot()
    {
        lock (_gate) return new CommSnapshot(_isDown, _lastReading, _lastReceivedAt);
    }

    /// <summary>성공 기록. 끊김→정상 전이면 true(= 재전송 신호).</summary>
    public bool OnSuccess(PlcReading r, DateTime at)
    {
        lock (_gate)
        {
            bool wasDown = _isDown;
            _isDown = false;
            _failures = 0;
            _lastReading = r;
            _lastReceivedAt = at;
            return wasDown;
        }
    }

    /// <summary>실패 기록. 연속 10회째에 끊김.</summary>
    public void OnFailure()
    {
        lock (_gate)
        {
            _failures++;
            if (_failures >= DownThreshold) _isDown = true;
        }
    }
}
