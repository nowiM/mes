using System.Text.Json;
using FakePlc.Core;
using MesServer.Data;
using MesServer.Logging;
using MesServer.Plc;
using MesServer.Services;

namespace MesServer.Endpoints;

public static class PlanEndpoints
{
    public static void MapPlanEndpoints(this WebApplication app)
    {
        var g = app.MapGroup("/api/plan").AddEndpointFilter<ApiFailureFilter>();

        g.MapGet("", async (PlanRepository repo) =>
            Results.Ok((await repo.GetAsync()).OrderBy(r => r.StartMin).Select(ToDto)))
            .WithName("GetPlan");

        // 요청 본문: PlanRowDto JSON 배열 [{start,end,productCode,targetQty}, ...]
        g.MapPut("", async (HttpRequest req, PlanRepository repo, CodeRepository codes, IPlcClient plc,
            PlcWriteGate gate, IMesLog log, Func<DateTime> now, CancellationToken ct) =>
        {
            var dtos = await ReadRows(req);
            if (dtos.Error is not null) return Results.BadRequest(new { message = dtos.Error });

            using var _ = await gate.EnterAsync(ct);
            var known = (await codes.ListAsync("PRODUCT")).Select(c => c.CodeValue).ToHashSet();
            var check = new PlanValidator().Check(dtos.Rows!, known);
            if (check.Errors.Count > 0)
                return Results.BadRequest(new
                {
                    message = "생산 계획 검사에 실패했습니다",
                    errors = check.Errors.Select(e => new { rowNo = e.RowNo, message = e.Message }),
                });

            try
            {
                await plc.WritePlanAsync(check.Rows, ct);
            }
            catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
            {
                var reason = (ex is PlcCommException pe ? pe.Reason : ex.Message).ReplaceLineEndings(" ");
                log.Write(LogKind.Collector, $"계획 쓰기 실패 원인={reason}");
                return Results.Json(new { message = "PLC에 계획을 쓰지 못했습니다. 저장하지 않았습니다" }, statusCode: 503);
            }

            log.Write(LogKind.Collector, $"계획 쓰기 성공 행수={check.Rows.Count}");
            await repo.ReplaceAsync(check.Rows, now());
            return Results.Ok(check.Rows.Select(ToDto));
        }).WithName("SavePlan");
    }

    private static PlanRowDto ToDto(PlanRow r) => new(Fmt(r.StartMin), Fmt(r.EndMin), r.ProductCode, r.TargetQty);

    private static string Fmt(int min) => $"{min / 60:00}:{min % 60:00}";

    private static async Task<(List<PlanRowDto>? Rows, string? Error)> ReadRows(HttpRequest req)
    {
        const string shape = "요청 본문은 {start,end,productCode,targetQty} 객체의 JSON 배열이어야 합니다";
        try
        {
            using var doc = await JsonDocument.ParseAsync(req.Body);
            if (doc.RootElement.ValueKind != JsonValueKind.Array) return (null, shape);
            var list = new List<PlanRowDto>();
            foreach (var e in doc.RootElement.EnumerateArray())
            {
                if (e.ValueKind != JsonValueKind.Object
                    || !e.TryGetProperty("start", out var s) || s.ValueKind != JsonValueKind.String
                    || !e.TryGetProperty("end", out var en) || en.ValueKind != JsonValueKind.String
                    || !e.TryGetProperty("productCode", out var p) || p.ValueKind != JsonValueKind.Number || !p.TryGetUInt16(out var code)
                    || !e.TryGetProperty("targetQty", out var q) || q.ValueKind != JsonValueKind.Number || !q.TryGetUInt16(out var qty))
                    return (null, shape + " (productCode·targetQty는 0~65535 정수)");
                list.Add(new PlanRowDto(s.GetString()!, en.GetString()!, code, qty));
            }
            return (list, null);
        }
        catch (JsonException)
        {
            return (null, shape);
        }
    }
}
