using MesServer.Logging;

namespace MesServer.Auth;

public record LoginRequest(string? Id, string? Pw);

public static class AuthEndpoints
{
    public static IEndpointRouteBuilder MapAuthEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapPost("/api/auth/login", async (LoginRequest? req, HttpContext ctx, AuthService auth, IMesLog log) =>
        {
            var remote = ctx.Connection.RemoteIpAddress?.ToString();
            var (sessionId, failure) = await auth.LoginAsync(req?.Id, req?.Pw, remote ?? "");
            if (failure is { } f)
            {
                var reason = f switch
                {
                    LoginFailure.IdMissing => "ID 미입력",
                    LoginFailure.PwMissing => "PW 미입력",
                    LoginFailure.UnknownId => "존재하지 않는 ID",
                    _ => "PW 불일치",
                };
                log.Write(LogKind.Client, $"{remote}:{ctx.Connection.RemotePort} 로그인 실패 원인={reason}");
                return f is LoginFailure.IdMissing or LoginFailure.PwMissing
                    ? Results.StatusCode(StatusCodes.Status400BadRequest)
                    : Results.StatusCode(StatusCodes.Status401Unauthorized);
            }

            ctx.Response.Cookies.Append(SessionMiddleware.CookieName, sessionId!, new CookieOptions
            {
                HttpOnly = true,
                SameSite = SameSiteMode.Strict,
                Path = "/",
                Secure = ctx.Request.IsHttps,
            });
            return Results.Ok(new { userId = req!.Id });
        });

        app.MapPost("/api/auth/logout", async (HttpContext ctx, AuthService auth) =>
        {
            if (ctx.Request.Cookies.TryGetValue(SessionMiddleware.CookieName, out var sid) && !string.IsNullOrEmpty(sid))
                await auth.LogoutAsync(sid);
            ctx.Response.Cookies.Delete(SessionMiddleware.CookieName, new CookieOptions
            {
                HttpOnly = true,
                SameSite = SameSiteMode.Strict,
                Path = "/",
                Secure = ctx.Request.IsHttps,
            });
            return Results.NoContent();
        });

        return app;
    }
}
