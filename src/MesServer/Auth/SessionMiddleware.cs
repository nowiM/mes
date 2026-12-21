namespace MesServer.Auth;

public class SessionMiddleware
{
    public const string CookieName = "mes_session";
    private const string LoginPath = "/api/auth/login";

    private readonly RequestDelegate _next;

    public SessionMiddleware(RequestDelegate next) => _next = next;

    public async Task InvokeAsync(HttpContext ctx, AuthService auth)
    {
        var path = ctx.Request.Path;
        var isApi = path.StartsWithSegments("/api");
        var isLogin = path.Equals(LoginPath, StringComparison.OrdinalIgnoreCase)
                      && HttpMethods.IsPost(ctx.Request.Method);
        if (!isApi || isLogin)
        {
            await _next(ctx);
            return;
        }

        if (ctx.Request.Cookies.TryGetValue(CookieName, out var sessionId)
            && !string.IsNullOrEmpty(sessionId)
            && await auth.ValidateAsync(sessionId) is not null)
        {
            await _next(ctx);
            return;
        }

        ctx.Response.StatusCode = StatusCodes.Status401Unauthorized;
    }
}
