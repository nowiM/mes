namespace FakePlc.Core;

/// <summary>계획 행 목록 ↔ 레지스터 블록(주소 100~172, 길이 73) 변환.</summary>
public static class PlanCodec
{
    public const int BlockLength = 1 + Reg.MaxPlanRows * Reg.PlanRowSize;

    public static ushort[] Encode(IReadOnlyList<PlanRow> rows)
    {
        if (rows.Count > Reg.MaxPlanRows)
            throw new ArgumentException("too many plan rows", nameof(rows));
        var regs = new ushort[BlockLength];
        regs[0] = (ushort)rows.Count;
        for (int i = 0; i < rows.Count; i++)
        {
            var r = rows[i];
            int o = 1 + i * Reg.PlanRowSize;
            regs[o] = (ushort)(r.StartMin / 60);
            regs[o + 1] = (ushort)(r.StartMin % 60);
            regs[o + 2] = (ushort)(r.EndMin / 60);
            regs[o + 3] = (ushort)(r.EndMin % 60);
            regs[o + 4] = r.ProductCode;
            regs[o + 5] = r.TargetQty;
        }
        return regs;
    }

    public static IReadOnlyList<PlanRow> Decode(ushort[] regs)
    {
        if (regs.Length != BlockLength)
            throw new ArgumentException($"expected {BlockLength} registers", nameof(regs));
        int count = Math.Min((int)regs[0], Reg.MaxPlanRows);
        var rows = new List<PlanRow>(count);
        for (int i = 0; i < count; i++)
        {
            int o = 1 + i * Reg.PlanRowSize;
            int start = regs[o] * 60 + regs[o + 1];
            if (start >= 1440) start = 0; // 시작 24:00 → 00:00 [RF-1]
            int end = regs[o + 2] * 60 + regs[o + 3];
            rows.Add(new PlanRow(start, end, regs[o + 4], regs[o + 5]));
        }
        return rows;
    }
}
