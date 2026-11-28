namespace SaaS.Api.Infrastructure.Security;

/// <summary>
/// Enforces X-CSRF-Protection: 1 header on cookie-authenticated auth endpoints (/refresh, /logout).
/// </summary>
public sealed class CsrfProtectionMiddleware(RequestDelegate next)
{
    public async Task InvokeAsync(HttpContext context)
    {
        var path = context.Request.Path.Value ?? string.Empty;
        if (HttpMethods.IsPost(context.Request.Method) &&
            (path.Equals("/api/v1/auth/refresh", StringComparison.OrdinalIgnoreCase) ||
             path.Equals("/api/v1/auth/logout", StringComparison.OrdinalIgnoreCase)))
        {
            if (!context.Request.Headers.TryGetValue("X-CSRF-Protection", out var val) || val != "1")
            {
                context.Response.StatusCode = StatusCodes.Status403Forbidden;
                await context.Response.WriteAsJsonAsync(new
                {
                    type = "https://tools.ietf.org/html/rfc9457",
                    title = "Forbidden",
                    status = 403,
                    detail = "Missing or invalid X-CSRF-Protection header.",
                    errorCode = "auth.csrf_validation_failed"
                });
                return;
            }
        }

        await next(context);
    }
}
