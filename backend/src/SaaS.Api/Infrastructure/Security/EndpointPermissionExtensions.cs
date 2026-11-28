using SaaS.SharedKernel;

namespace SaaS.Api.Infrastructure.Security;

public static class EndpointPermissionExtensions
{
    public static RouteHandlerBuilder RequirePermission(this RouteHandlerBuilder builder, string permission)
    {
        return builder.AddEndpointFilter(async (context, next) =>
        {
            var tenantContext = context.HttpContext.RequestServices.GetRequiredService<ITenantContext>();
            if (!tenantContext.HasPermission(permission))
            {
                return Results.Problem(
                    type: "https://tools.ietf.org/html/rfc9457",
                    title: "Forbidden",
                    statusCode: StatusCodes.Status403Forbidden,
                    detail: $"Missing required permission '{permission}'.",
                    extensions: new Dictionary<string, object?>
                    {
                        ["errorCode"] = "rbac.permission_denied"
                    });
            }

            return await next(context);
        });
    }
}
