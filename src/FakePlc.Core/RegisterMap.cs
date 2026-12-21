namespace FakePlc.Core;

/// <summary>PLC 홀딩 레지스터 주소 맵 (16비트, 0~65,535).</summary>
public static class Reg
{
    public const ushort Equipment = 0;
    public const ushort CurrentProduct = 1;
    public const ushort NextProduct = 2;
    public const ushort Qty = 3;
    public const ushort Running = 4;
    public const ushort CurrentSpm = 5;
    public const ushort TargetSpm = 6;
    public const ushort TargetQty = 7;

    public const ushort PlanCount = 100;
    public const ushort PlanBase = 101;
    public const int PlanRowSize = 6;
    public const int MaxPlanRows = 12;

    public const ushort N = 200;
    public const ushort M = 201;
    public const ushort K = 202;

    /// <summary>계획 행 시작 주소. rowNo1Based는 1~12.</summary>
    public static ushort PlanRowAddress(int rowNo1Based)
    {
        if (rowNo1Based < 1 || rowNo1Based > MaxPlanRows)
            throw new ArgumentOutOfRangeException(nameof(rowNo1Based));
        return (ushort)(PlanBase + (rowNo1Based - 1) * PlanRowSize);
    }
}
