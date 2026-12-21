using MesServer.Endpoints;

namespace MesServer.Logging;

/// <summary>
/// 파이프라인 맨 앞에서 모든 요청을 클라이언트 로그에 `IP:포트 METHOD /경로`(쿼리 문자열 제외)로 남긴다(SVR-011).
/// 요청 처리 중 클라이언트가 끊으면(`RequestAborted`) `IP:포트 연결 끊김(요청 처리 중)`(SVR-012) — 연결 유지 감지는 하지 않는다.
/// 엔드포인트 밖으로 새어 나온 예외는 API 로그(SVR-013) + 500.
/// </summary>
public sealed class RequestLogMiddleware
{
    private readonly RequestDelegate _next;
    private readonly IMesLog _log;

    public RequestLogMiddleware(RequestDelegate next, IMesLog log)
    {
        _next = next;
        _log = log;
    }

    public async Task InvokeAsync(HttpContext ctx)
    {
        var remote = $"{ctx.Connection.RemoteIpAddress}:{ctx.Connection.RemotePort}";
        _log.Write(LogKind.Client, $"{remote} {ctx.Request.Method} {ctx.Request.PathBase}{ctx.Request.Path}");

        try
        {
            await _next(ctx);
        }
        catch (OperationCanceledException) when (ctx.RequestAborted.IsCancellationRequested)
        {
            // 클라이언트가 이미 끊었으므로 응답은 의미 없다. 아래에서 연결 끊김만 기록한다.
        }
        catch (BadHttpRequestException ex)
        {
            if (!ctx.Response.HasStarted) ctx.Response.StatusCode = ex.StatusCode;
        }
        catch (Exception ex)
        {
            ApiFailureFilter.LogFailure(ctx, ex);
            if (ctx.Response.HasStarted) throw;
            ctx.Response.Clear();
            await Results.Problem(statusCode: StatusCodes.Status500InternalServerError, title: "서버 오류")
                .ExecuteAsync(ctx);
        }

        if (ctx.RequestAborted.IsCancellationRequested)
            _log.Write(LogKind.Client, $"{remote} 연결 끊김(요청 처리 중)");
    }
}
