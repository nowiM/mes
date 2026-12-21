using FakePlc.Core;
using MesServer.Services;

namespace MesServer.Tests.Services;

public class PlanValidatorTests
{
    static readonly HashSet<ushort> Known = new() { 1, 2, 3, 4 };
    static readonly PlanValidator V = new();

    static PlanRowDto R(string s, string e, ushort code = 1, ushort qty = 100) => new(s, e, code, qty);

    static List<PlanRowDto> DefaultDtos() => new()
    {
        R("09:00", "12:00", 1, 5000), R("12:00", "13:00", 0, 0), R("13:00", "17:00", 2, 6000),
        R("17:00", "18:00", 0, 0), R("18:00", "24:00", 3, 10000), R("24:00", "09:00", 4, 20000),
    };

    [Fact]
    public void Valid_default_plan_passes()
    {
        var rows = DefaultDtos();
        rows[5] = R("00:00", "09:00", 4, 20000);
        Assert.Empty(V.Validate(rows, Known));
    }

    [Fact]
    public void Start_after_end_rejected()
    {
        var e = V.Validate(new[] { R("10:00", "09:00") }, Known);
        Assert.Contains(e, x => x.RowNo == 1);
        Assert.Single(e);
        Assert.NotEmpty(V.Validate(new[] { R("10:00", "10:00") }, Known));
    }

    [Fact]
    public void Overlap_rejected_touching_ok()
    {
        Assert.Empty(V.Validate(new[] { R("09:00", "10:00"), R("10:00", "11:00") }, Known));
        var e = V.Validate(new[] { R("10:00", "11:00"), R("09:00", "10:01") }, Known);
        var err = Assert.Single(e);
        Assert.Equal(2, err.RowNo); // sorted by start: 09:00 is row 1, 10:00 is row 2
    }

    [Fact]
    public void Unknown_product_code_rejected_zero_ok()
    {
        var e = V.Validate(new[] { R("09:00", "10:00", 99, 100) }, Known);
        Assert.Equal(1, Assert.Single(e).RowNo);
        Assert.Empty(V.Validate(new[] { R("09:00", "10:00", 0, 0) }, Known));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(30001)]
    public void Target_zero_or_30001_rejected_for_production_row(int qty)
    {
        var e = V.Validate(new[] { R("09:00", "10:00", 1, (ushort)qty) }, Known);
        Assert.Single(e);
    }

    [Fact]
    public void Target_30000_and_1_accepted()
    {
        Assert.Empty(V.Validate(new[] { R("09:00", "10:00", 1, 30000), R("10:00", "11:00", 1, 1) }, Known));
    }

    [Fact]
    public void More_than_12_rows_rejected()
    {
        var rows = Enumerable.Range(0, 13).Select(i => R($"{i:00}:00", $"{i:00}:30")).ToList();
        Assert.NotEmpty(V.Validate(rows, Known));
        Assert.Empty(V.Validate(rows.Take(12).ToList(), Known));
    }

    [Fact]
    public void Zero_rows_accepted()
    {
        Assert.Empty(V.Validate(Array.Empty<PlanRowDto>(), Known));
    }

    [Theory]
    [InlineData("9:00", "10:00")]
    [InlineData("09:00", "10:0")]
    [InlineData("0900", "10:00")]
    [InlineData("25:00", "26:00")]
    [InlineData("09:60", "10:00")]
    [InlineData("09:00", "24:30")]
    [InlineData("09:00", "00:00")]
    [InlineData("", "10:00")]
    [InlineData("09:00", "ab:cd")]
    public void Bad_time_format_rejected(string s, string e)
    {
        Assert.NotEmpty(V.Validate(new[] { R(s, e) }, Known));
    }

    [Fact]
    public void Start_24_00_normalized_to_00_00()
    {
        var check = V.Check(new[] { R("24:00", "09:00", 4, 20000), R("09:00", "12:00", 1, 5000) }, Known);
        Assert.Empty(check.Errors);
        Assert.Equal(new PlanRow(0, 540, 4, 20000), check.Rows[0]); // sorted first
        Assert.Equal(new PlanRow(540, 720, 1, 5000), check.Rows[1]);
    }

    [Fact]
    public void Lunch_row_target_normalized_to_zero()
    {
        var check = V.Check(new[] { R("12:00", "13:00", 0, 777) }, Known);
        Assert.Empty(check.Errors);
        Assert.Equal(new PlanRow(720, 780, 0, 0), check.Rows[0]);
    }

    [Fact]
    public void All_errors_returned_not_just_first()
    {
        var e = V.Validate(new[] { R("10:00", "09:00"), R("11:00", "12:00", 99, 0) }, Known);
        Assert.True(e.Count >= 3);
    }
}
