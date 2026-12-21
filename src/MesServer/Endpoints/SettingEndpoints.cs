using System.Text.Json;
using FakePlc.Core;
using MesServer.Data;
using MesServer.Logging;
using MesServer.Plc;
using MesServer.Services;

namespace MesServer.Endpoints;

public static class SettingEndpoints
{
    private const ushort EquipmentCode = 1;

    public static void MapSettingEndpoints(this WebApplication app)
    {
        var g = app.MapGroup("/api/settings").AddEndpointFilter<ApiFailureFilter>();

        g.MapGet("", async (SettingRepository repo) => Results.Ok(ToDto(await repo.GetAsync(EquipmentCode))))
            .WithName("GetSettings");

        // 요청 본문: { n, m, k, targetSpm } (정수)
        g.MapPut("", async (HttpRequest req, SettingRepository repo, IPlcClient plc,
            PlcWriteGate gate, IMesLog log, Func<DateTime> now, CancellationToken ct) =>
        {
            var body = await ReadBody(req);
            if (body.Error is not null) return Results.BadRequest(new { message = body.Error, errors = new[] { body.Error } });

            var (n, m, k, spm) = body.Values;
            var errors = SettingValidator.Validate(n, m, k, spm);
            if (errors.Count > 0)
                return Results.BadRequest(new { message = "설정값 검사에 실패했습니다", errors });

            using var _ = await gate.EnterAsync(ct);
            var s = new PlcSettings((ushort)n!.Value, (ushort)m!.Value, (ushort)k!.Value, (ushort)spm!.Value);
            try
            {
                await plc.WriteSettingsAsync(s, ct);
            }
            catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
            {
                var reason = (ex is PlcCommException pe ? pe.Reason : ex.Message).ReplaceLineEndings(" ");
                log.Write(LogKind.Collector, $"설정 쓰기 실패 원인={reason}");
                return Results.Json(new { message = "PLC에 설정을 쓰지 못했습니다. 저장하지 않았습니다" }, statusCode: 503);
            }

            log.Write(LogKind.Collector, $"설정 쓰기 성공 N={s.N} M={s.M} K={s.K} 목표SPM={s.TargetSpm}");
            await repo.SaveAsync(EquipmentCode, s, now());
            return Results.Ok(ToDto(s));
        }).WithName("SaveSettings");
    }

    private static object ToDto(PlcSettings s) => new { n = s.N, m = s.M, k = s.K, targetSpm = s.TargetSpm };

    private static async Task<((int? N, int? M, int? K, int? Spm) Values, string? Error)> ReadBody(HttpRequest req)
    {
        const string shape = "요청 본문은 {n,m,k,targetSpm} 정수 JSON 객체여야 합니다";
        try
        {
            using var doc = await JsonDocument.ParseAsync(req.Body);
            if (doc.RootElement.ValueKind != JsonValueKind.Object) return (default, shape);
            var vals = new int?[4];
            var names = new[] { "n", "m", "k", "targetSpm" };
            for (var i = 0; i < 4; i++)
            {
                if (!doc.RootElement.TryGetProperty(names[i], out var e) || e.ValueKind == JsonValueKind.Null) continue;
                if (e.ValueKind != JsonValueKind.Number || !e.TryGetInt32(out var v))
                    return (default, $"{names[i]}은(는) 정수여야 합니다");
                vals[i] = v;
            }
            return ((vals[0], vals[1], vals[2], vals[3]), null);
        }
        catch (JsonException)
        {
            return (default, shape);
        }
    }
}
