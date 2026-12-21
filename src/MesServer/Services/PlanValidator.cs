using System.Globalization;
using System.Text.RegularExpressions;
using FakePlc.Core;

namespace MesServer.Services;

public record PlanRowDto(string Start, string End, ushort ProductCode, ushort TargetQty);

public record PlanError(int RowNo, string Message);

/// <summary>검증·정규화 결과. Errors가 비어 있을 때만 Rows(시작 시각순, 정규화 완료)를 쓴다.</summary>
public record PlanCheck(IReadOnlyList<PlanRow> Rows, IReadOnlyList<PlanError> Errors);

public class PlanValidator
{
    public const int MaxRows = 12;
    public const int MaxTarget = 30000;
    private static readonly Regex TimeFormat = new(@"^(\d{2}):(\d{2})$", RegexOptions.Compiled);

    public IReadOnlyList<PlanError> Validate(IReadOnlyList<PlanRowDto> rows, ISet<ushort> knownProductCodes) =>
        Check(rows, knownProductCodes).Errors;

    /// <summary>
    /// 시작 시각순 정렬(행 번호 1부터) 후 검사한다. 시작 24:00은 00:00으로 정규화 [RF-1],
    /// 비생산(코드 0) 행의 목표수량은 0으로 정규화한다. 모든 위반을 모아 돌려준다.
    /// </summary>
    public PlanCheck Check(IReadOnlyList<PlanRowDto> rows, ISet<ushort> knownProductCodes)
    {
        var errors = new List<PlanError>();
        var parsed = rows.Select((r, i) => (Dto: r, Index: i, Start: ParseStart(r.Start), End: ParseEnd(r.End)))
            .OrderBy(x => x.Start ?? int.MaxValue).ThenBy(x => x.Index)
            .ToList();

        if (parsed.Count > MaxRows)
            errors.Add(new PlanError(0, $"계획은 최대 {MaxRows}행까지 입력할 수 있습니다"));

        var result = new List<PlanRow>();
        var maxEnd = -1;
        for (var i = 0; i < parsed.Count; i++)
        {
            var no = i + 1;
            var (dto, _, start, end) = parsed[i];
            if (start is null) errors.Add(new PlanError(no, "시작 시각은 HH:mm 형식(00:00~24:00)이어야 합니다"));
            if (end is null) errors.Add(new PlanError(no, "종료 시각은 HH:mm 형식(00:01~24:00)이어야 합니다"));
            if (start is not null && end is not null)
            {
                if (start >= end) errors.Add(new PlanError(no, "시작 시각은 종료 시각보다 빨라야 합니다"));
                else
                {
                    if (start < maxEnd) errors.Add(new PlanError(no, "다른 행과 시간이 겹칩니다"));
                    maxEnd = Math.Max(maxEnd, end.Value);
                }
            }

            ushort target = dto.TargetQty;
            if (dto.ProductCode == 0) target = 0;
            else
            {
                if (!knownProductCodes.Contains(dto.ProductCode))
                    errors.Add(new PlanError(no, "등록되지 않은 제품 코드입니다"));
                if (dto.TargetQty < 1 || dto.TargetQty > MaxTarget)
                    errors.Add(new PlanError(no, $"목표수량은 1~{MaxTarget} 범위여야 합니다"));
            }

            if (start is not null && end is not null)
                result.Add(new PlanRow(start.Value, end.Value, dto.ProductCode, target));
        }
        return new PlanCheck(result, errors);
    }

    /// <summary>"HH:mm" → 분. 시작은 00:00~23:59 또는 24:00(→0).</summary>
    private static int? ParseStart(string? s)
    {
        var m = ParseMinutes(s);
        if (m is null) return null;
        return m == 1440 ? 0 : m < 1440 ? m : null;
    }

    /// <summary>종료는 00:01~24:00.</summary>
    private static int? ParseEnd(string? s)
    {
        var m = ParseMinutes(s);
        return m is >= 1 and <= 1440 ? m : null;
    }

    private static int? ParseMinutes(string? s)
    {
        if (s is null) return null;
        var match = TimeFormat.Match(s);
        if (!match.Success) return null;
        var h = int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture);
        var min = int.Parse(match.Groups[2].Value, CultureInfo.InvariantCulture);
        if (h > 24 || min > 59 || (h == 24 && min != 0)) return null;
        return h * 60 + min;
    }
}
