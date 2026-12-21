namespace FakePlc.Core;

public class DutyCycleClock
{
    private int _runSeconds;
    private int _cycleSeconds;
    private long _elapsed;

    public DutyCycleClock(int runMinutes, int stopMinutes) => Reset(runMinutes, stopMinutes);

    public bool IsRunning => _elapsed < _runSeconds;

    public void AdvanceSeconds(int seconds) => _elapsed = (_elapsed + seconds) % _cycleSeconds;

    public void Reset(int runMinutes, int stopMinutes)
    {
        _runSeconds = runMinutes * 60;
        _cycleSeconds = (runMinutes + stopMinutes) * 60;
        _elapsed = 0;
    }
}
