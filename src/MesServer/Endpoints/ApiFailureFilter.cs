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
        catch (Exception ex)
        {
            var endpoint = context.HttpContext.GetEndpoint();
            var name = endpoint?.Metadata.GetMetadata<IEndpointNameMetadata>()?.EndpointName
                       ?? (endpoint as RouteEndpoint)?.RoutePattern.RawText
                       ?? context.HttpContext.Request.Path.Value
                       ?? "unknown";
            var cause = ex.Message.ReplaceLineEndings(" ");
            context.HttpContext.RequestServices.GetRequiredService<IMesLog>()
                .Write(LogKind.Api, $"API 실패 함수={name} 원인={cause}");
            return Results.Problem(statusCode: StatusCodes.Status500InternalServerError, title: "서버 오류");
        }
    }
}
