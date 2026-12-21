using System.Text.Json;
using MesServer.Data;

namespace MesServer.Endpoints;

public static class CodeEndpoints
{
    private const int MaxName = 100;
    private const int MaxPartNo = 50;

    public static void MapCodeEndpoints(this WebApplication app)
    {
        var g = app.MapGroup("/api/codes").AddEndpointFilter<ApiFailureFilter>();

        g.MapGet("", async (string? type, CodeRepository repo) =>
        {
            if (type is not null && !ValidType(type)) return Bad("codeType은 EQUIPMENT 또는 PRODUCT만 사용할 수 있습니다");
            var items = await repo.ListAsync(type);
            return Results.Ok(items.Select(ToDto));
        }).WithName("GetCodes");

        g.MapPost("", async (HttpRequest req, CodeRepository repo) =>
        {
            var body = await ReadBody(req);
            if (body is null) return Bad("요청 본문이 올바른 JSON 객체가 아닙니다");
            var b = body.Value;

            if (!b.TryGetProperty("codeType", out var t) || t.ValueKind != JsonValueKind.String || !ValidType(t.GetString()!))
                return Bad("codeType은 EQUIPMENT 또는 PRODUCT만 사용할 수 있습니다");
            if (!b.TryGetProperty("codeValue", out var v) || v.ValueKind != JsonValueKind.Number || !v.TryGetInt32(out var value))
                return Bad("codeValue는 1~65535 정수여야 합니다");
            if (value == 0) return Bad("코드값 0은 사용할 수 없습니다");
            if (value < 1 || value > ushort.MaxValue) return Bad("codeValue는 1~65535 정수여야 합니다");

            var fields = ReadNameAndPartNo(b, t.GetString()!);
            if (fields.Error is not null) return Bad(fields.Error);

            var item = new CodeItem(t.GetString()!, (ushort)value, fields.Name, fields.PartNo);
            if (!await repo.InsertAsync(item)) return Results.Json(new { message = "이미 등록된 코드입니다" }, statusCode: 409);
            return Results.Created($"/api/codes/{item.CodeType}/{item.CodeValue}", ToDto(item));
        }).WithName("CreateCode");

        g.MapPut("{type}/{value}", async (string type, string value, HttpRequest req, CodeRepository repo) =>
        {
            var key = ParseKey(type, value, out var err);
            if (key is null) return Bad(err!);
            var body = await ReadBody(req);
            if (body is null) return Bad("요청 본문이 올바른 JSON 객체가 아닙니다");

            var fields = ReadNameAndPartNo(body.Value, type);
            if (fields.Error is not null) return Bad(fields.Error);

            var item = new CodeItem(type, key.Value, fields.Name, fields.PartNo);
            if (!await repo.UpdateAsync(item)) return Results.NotFound(new { message = "코드를 찾을 수 없습니다" });
            return Results.Ok(ToDto(item));
        }).WithName("UpdateCode");

        g.MapDelete("{type}/{value}", async (string type, string value, CodeRepository repo) =>
        {
            var key = ParseKey(type, value, out var err);
            if (key is null) return Bad(err!);
            return await repo.DeleteAsync(type, key.Value)
                ? Results.NoContent()
                : Results.NotFound(new { message = "코드를 찾을 수 없습니다" });
        }).WithName("DeleteCode");
    }

    private static bool ValidType(string t) => t is "EQUIPMENT" or "PRODUCT";

    private static IResult Bad(string message) => Results.BadRequest(new { message });

    private static object ToDto(CodeItem i) => new { codeType = i.CodeType, codeValue = (int)i.CodeValue, name = i.Name, partNo = i.PartNo };

    private static ushort? ParseKey(string type, string value, out string? error)
    {
        error = null;
        if (!ValidType(type)) { error = "codeType은 EQUIPMENT 또는 PRODUCT만 사용할 수 있습니다"; return null; }
        if (!int.TryParse(value, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var n)
            || n > ushort.MaxValue)
        { error = "codeValue는 1~65535 정수여야 합니다"; return null; }
        if (n == 0) { error = "코드값 0은 사용할 수 없습니다"; return null; }
        return (ushort)n;
    }

    private static async Task<JsonElement?> ReadBody(HttpRequest req)
    {
        try
        {
            using var doc = await JsonDocument.ParseAsync(req.Body);
            return doc.RootElement.ValueKind == JsonValueKind.Object ? doc.RootElement.Clone() : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static (string? Name, string? PartNo, string? Error) ReadNameAndPartNo(JsonElement b, string type)
    {
        var (name, e1) = OptionalString(b, "name", MaxName);
        if (e1 is not null) return (null, null, e1);
        var (partNo, e2) = OptionalString(b, "partNo", MaxPartNo);
        if (e2 is not null) return (null, null, e2);
        // 품번은 제품 코드에만 있다. 설비는 무시하고 null로 저장한다.
        return (name, type == "PRODUCT" ? partNo : null, null);
    }

    private static (string? Value, string? Error) OptionalString(JsonElement b, string prop, int max)
    {
        if (!b.TryGetProperty(prop, out var e) || e.ValueKind == JsonValueKind.Null) return (null, null);
        if (e.ValueKind != JsonValueKind.String) return (null, $"{prop}은 문자열이어야 합니다");
        var s = e.GetString()!;
        return s.Length > max ? (null, $"{prop}은 {max}자 이하여야 합니다") : (s, null);
    }
}
