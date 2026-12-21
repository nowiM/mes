using MesServer.Logging;

namespace MesServer.Endpoints;

/// <summary>미처리 예외를 API 로그(`API 실패 함수=<이름> 원인=<메시지>`)에 남기고 500으로 응답한다.</summary>
public sealed class ApiFailureFilter : IEndpointFilter
{
    public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        try
        {
            return await next(context);
        }
        catch (OperationCanceledException) when (context.HttpContext.RequestAborted.IsCancellationRequested)
        {
            throw; // 클라이언트가 끊은 것: API 실패가 아니다(RequestLogMiddleware가 연결 끊김으로 기록).
        }
        catch (BadHttpRequestException)
        {
            throw; // 잘못된 요청은 400 그대로 둔다.
        }
        catch (Exception ex)
        {
            LogFailure(context.HttpContext, ex);
            return Results.Problem(statusCode: StatusCodes.Status500InternalServerError, title: "서버 오류");
        }
    }

    /// <summary>실패한 함수 이름: 엔드포인트 이름 → 라우트 패턴 → 요청 경로 순.</summary>
    public static string EndpointName(HttpContext ctx)
    {
        var endpoint = ctx.GetEndpoint();
        return endpoint?.Metadata.GetMetadata<IEndpointNameMetadata>()?.EndpointName
               ?? (endpoint as RouteEndpoint)?.RoutePattern.RawText
               ?? ctx.Request.Path.Value
               ?? "unknown";
    }

    /// <summary>API 로그에 `API 실패 함수=<이름> 원인=<메시지>` 한 줄을 남긴다.</summary>
    public static void LogFailure(HttpContext ctx, Exception ex)
    {
        var cause = ex.Message.ReplaceLineEndings(" ");
        ctx.RequestServices.GetRequiredService<IMesLog>()
            .Write(LogKind.Api, $"API 실패 함수={EndpointName(ctx)} 원인={cause}");
    }
}
