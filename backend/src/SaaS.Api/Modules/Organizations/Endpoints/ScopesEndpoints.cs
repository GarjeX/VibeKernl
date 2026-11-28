using Microsoft.EntityFrameworkCore;
using SaaS.Api.Infrastructure.Persistence;
using SaaS.Api.Infrastructure.Security;
using SaaS.Api.Infrastructure.Web;
using SaaS.Api.Modules.Organizations.Domain;
using SaaS.Api.Modules.Usage.Contracts;
using SaaS.SharedKernel;
using Wolverine;

namespace SaaS.Api.Modules.Organizations.Endpoints;

public sealed record CreateScopeRequest(Guid? ParentScopeId, string ScopeType, string Name, string Code);
public sealed record UpdateScopeRequest(string Name, Guid? ParentScopeId, bool? IsArchived);

public static class ScopesEndpoints
{
    public static void MapScopesEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/v1/organizations/{organizationId:guid}/scopes")
            .WithTags("Scopes")
            .RequireAuthorization();

        group.MapGet("/", async (
            Guid organizationId,
            bool? includeArchived,
            AppDbContext db,
            CancellationToken ct) =>
        {
            await using var tx = await db.Database.BeginTransactionAsync(ct);
            var query = db.TenantScopes.AsNoTracking().Where(s => s.TenantId == organizationId);
            if (includeArchived != true)
                query = query.Where(s => !s.IsArchived);

            var scopes = await query.OrderBy(s => s.Path).ThenBy(s => s.Name)
                .Select(s => new
                {
                    s.Id,
                    s.ParentScopeId,
                    s.ScopeType,
                    s.Name,
                    s.Code,
                    s.Path,
                    s.Depth,
                    s.IsArchived,
                    s.CreatedAt
                })
                .ToListAsync(ct);
            await tx.CommitAsync(ct);
            return Results.Ok(scopes);
        }).RequirePermission(PermissionCatalog.ScopesRead);

        group.MapPost("/", async (
            Guid organizationId,
            CreateScopeRequest req,
            ITenantContext tenantContext,
            AppDbContext db,
            IQuotaService quotaService,
            IMessageBus bus,
            HttpContext httpContext,
            CancellationToken ct) =>
        {
            if (string.IsNullOrWhiteSpace(req.Name) || string.IsNullOrWhiteSpace(req.Code) || string.IsNullOrWhiteSpace(req.ScopeType))
                return Result.Failure(Error.Validation("scopes.invalid_input", "ScopeType, Name, and Code are required.")).ToProblemResult(httpContext);

            await using var tx = await db.Database.BeginTransactionAsync(ct);
            var quotaResult = await quotaService.TryConsumeAsync(organizationId, "sub_scopes", 1, req.Code, ct);
            if (quotaResult.IsFailure)
            {
                await tx.RollbackAsync(ct);
                return Results.Problem(
                    type: "https://tools.ietf.org/html/rfc9457",
                    title: "Quota Exceeded",
                    statusCode: StatusCodes.Status402PaymentRequired,
                    detail: quotaResult.Error.Message,
                    extensions: new Dictionary<string, object?> { ["errorCode"] = quotaResult.Error.Code });
            }
            var normalizedCode = req.Code.Trim().ToUpperInvariant();
            var exists = await db.TenantScopes.AnyAsync(s => s.TenantId == organizationId && s.Code == normalizedCode, ct);
            if (exists)
                return Result.Failure(Error.Conflict("scopes.code_conflict", "Scope code already exists in this organization.")).ToProblemResult(httpContext);

            var scope = new TenantScope
            {
                TenantId = organizationId,
                ParentScopeId = req.ParentScopeId,
                ScopeType = req.ScopeType.Trim(),
                Name = req.Name.Trim(),
                Code = normalizedCode
            };

            if (req.ParentScopeId is { } parentId)
            {
                var parent = await db.TenantScopes.AsNoTracking()
                    .FirstOrDefaultAsync(s => s.TenantId == organizationId && s.Id == parentId, ct);
                if (parent is null)
                    return Result.Failure(Error.NotFound("scopes.parent_not_found", "Parent scope not found.")).ToProblemResult(httpContext);

                scope.Path = $"{parent.Path}{scope.Id}/";
                scope.Depth = parent.Depth + 1;
            }
            else
            {
                scope.Path = $"/{scope.Id}/";
                scope.Depth = 0;
            }

            db.TenantScopes.Add(scope);
            await db.SaveChangesAsync(ct);

            await bus.PublishAsync(new AuditLogIntegrationEvent(
                organizationId, tenantContext.UserId, scope.Id,
                "scope.created", "TenantScope", scope.Id.ToString(),
                httpContext.Connection.RemoteIpAddress?.ToString(),
                httpContext.Request.Headers.UserAgent.ToString(),
                $"{{\"code\":\"{scope.Code}\"}}",
                DateTimeOffset.UtcNow));
            await tx.CommitAsync(ct);

            return Results.Created($"/api/v1/organizations/{organizationId}/scopes/{scope.Id}", scope);
        }).RequirePermission(PermissionCatalog.ScopesCreate);

        group.MapPatch("/{scopeId:guid}", async (
            Guid organizationId,
            Guid scopeId,
            UpdateScopeRequest req,
            ITenantContext tenantContext,
            AppDbContext db,
            IMessageBus bus,
            HttpContext httpContext,
            CancellationToken ct) =>
        {
            await using var tx = await db.Database.BeginTransactionAsync(ct);
            var scope = await db.TenantScopes.FirstOrDefaultAsync(s => s.TenantId == organizationId && s.Id == scopeId, ct);
            if (scope is null) return Results.NotFound();

            scope.Name = req.Name.Trim();
            if (req.IsArchived is { } archived)
                scope.IsArchived = archived;
            scope.UpdatedAt = DateTimeOffset.UtcNow;

            await db.SaveChangesAsync(ct);
            await bus.PublishAsync(new AuditLogIntegrationEvent(
                organizationId, tenantContext.UserId, scope.Id,
                "scope.updated", "TenantScope", scope.Id.ToString(),
                httpContext.Connection.RemoteIpAddress?.ToString(),
                httpContext.Request.Headers.UserAgent.ToString(),
                "{}",
                DateTimeOffset.UtcNow));
            await tx.CommitAsync(ct);

            return Results.Ok(scope);
        }).RequirePermission(PermissionCatalog.ScopesUpdate);

        group.MapDelete("/{scopeId:guid}", async (
            Guid organizationId,
            Guid scopeId,
            ITenantContext tenantContext,
            AppDbContext db,
            IMessageBus bus,
            HttpContext httpContext,
            CancellationToken ct) =>
        {
            await using var tx = await db.Database.BeginTransactionAsync(ct);
            var scope = await db.TenantScopes.FirstOrDefaultAsync(s => s.TenantId == organizationId && s.Id == scopeId, ct);
            if (scope is null) return Results.NotFound();

            if (!scope.IsArchived)
                return Result.Failure(Error.Conflict("scopes.must_archive_first", "Archive the scope before deleting.")).ToProblemResult(httpContext);

            var hasChildren = await db.TenantScopes.AnyAsync(s => s.TenantId == organizationId && s.ParentScopeId == scopeId, ct);
            if (hasChildren)
                return Result.Failure(Error.Conflict("scopes.has_children", "Cannot delete a scope with active child scopes.")).ToProblemResult(httpContext);

            scope.DeletedAt = DateTimeOffset.UtcNow;
            scope.UpdatedAt = DateTimeOffset.UtcNow;
            await db.SaveChangesAsync(ct);

            await bus.PublishAsync(new AuditLogIntegrationEvent(
                organizationId, tenantContext.UserId, scope.Id,
                "scope.deleted", "TenantScope", scope.Id.ToString(),
                httpContext.Connection.RemoteIpAddress?.ToString(),
                httpContext.Request.Headers.UserAgent.ToString(),
                "{}",
                DateTimeOffset.UtcNow));
            await tx.CommitAsync(ct);

            return Results.NoContent();
        }).RequirePermission(PermissionCatalog.ScopesDelete);
    }
}
