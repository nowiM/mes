using FakePlc.Core;
using Xunit;

namespace FakePlc.Tests;

public class PlanCodecTests
{
    [Fact]
    public void Encode_default_plan_row1()
    {
        var regs = PlanCodec.Encode(DefaultPlan.Rows);
        Assert.Equal(73, regs.Length);
        Assert.Equal((ushort)6, regs[0]);
        Assert.Equal(new ushort[] { 9, 0, 12, 0, 1, 5000 }, regs[1..7]);
    }

    [Fact]
    public void Encode_lunch_row_has_product0_target0()
    {
        var regs = PlanCodec.Encode(DefaultPlan.Rows);
        Assert.Equal(new ushort[] { 12, 0, 13, 0, 0, 0 }, regs[7..13]);
    }

    [Fact]
    public void Encode_last_row_end_24h()
    {
        var regs = PlanCodec.Encode(DefaultPlan.Rows);
        Assert.Equal(new ushort[] { 18, 0, 24, 0, 3, 10000 }, regs[25..31]);
    }

    [Fact]
    public void Decode_roundtrips_default_plan()
    {
        var decoded = PlanCodec.Decode(PlanCodec.Encode(DefaultPlan.Rows));
        Assert.Equal(DefaultPlan.Rows, decoded);
    }

    [Fact]
    public void Decode_start_24h_is_normalized_to_0()
    {
        var regs = new ushort[73];
        regs[0] = 1;
        new ushort[] { 24, 0, 9, 0, 4, 20000 }.CopyTo(regs, 1);
        var rows = PlanCodec.Decode(regs);
        Assert.Single(rows);
        Assert.Equal(0, rows[0].StartMin);
        Assert.Equal(540, rows[0].EndMin);
    }

    [Fact]
    public void Decode_count_zero_returns_empty()
    {
        Assert.Empty(PlanCodec.Decode(new ushort[73]));
    }
}
