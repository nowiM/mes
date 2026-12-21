using FakePlc.Core;

namespace FakePlc.Tests;

public class FakeClock : IClock
{
    public FakeClock(DateTime now) => Now = now;

    public DateTime Now { get; set; }

    public static FakeClock At(int hour, int minute) => new(new DateTime(2026, 1, 1, hour, minute, 0));

    public void Set(int hour, int minute) => Now = new DateTime(2026, 1, 1, hour, minute, 0);
}
