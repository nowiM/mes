namespace FakePlc.Core;

/// <summary>생산 계획 한 행. 분 단위(0:00 기준). StartMin 0~1439, EndMin 1~1440.</summary>
public record PlanRow(int StartMin, int EndMin, ushort ProductCode, ushort TargetQty)
{
    public bool IsProduction => ProductCode != 0;
}
