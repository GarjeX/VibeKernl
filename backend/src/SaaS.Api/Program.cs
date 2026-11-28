using System.Text;
using System.Threading.RateLimiting;
using FluentValidation;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;
using SaaS.Api.Infrastructure.Email;
using SaaS.Api.Infrastructure.Persistence;
using SaaS.Api.Infrastructure.Security;
using SaaS.Api.Infrastructure.Web;
using SaaS.Api.Modules.AuditLogs.Endpoints;
using SaaS.Api.Modules.Auth.Application;
using SaaS.Api.Modules.Auth.Contracts;
using SaaS.Api.Modules.Auth.Endpoints;
using SaaS.Api.Modules.Auth.Infrastructure;
using SaaS.Api.Modules.Billing.Application;
using SaaS.Api.Modules.Billing.Contracts;
using SaaS.Api.Modules.Billing.Endpoints;
using SaaS.Api.Modules.Billing.Infrastructure;
using SaaS.Api.Modules.FeatureFlags.Application;
using SaaS.Api.Modules.FeatureFlags.Endpoints;
using SaaS.Api.Modules.Memberships.Endpoints;
using SaaS.Api.Modules.Notifications.Endpoints;
using SaaS.Api.Modules.Organizations.Application;
using SaaS.Api.Modules.Organizations.Endpoints;
using SaaS.Api.Modules.RBAC.Application;
using SaaS.Api.Modules.RBAC.Endpoints;
using SaaS.Api.Modules.Usage.Application;
using SaaS.Api.Modules.Usage.Contracts;
using SaaS.Api.Modules.Usage.Endpoints;
using SaaS.Api.Modules.Users.Endpoints;
using SaaS.SharedKernel;
using Scalar.AspNetCore;
using Serilog;
using Wolverine;
using Wolverine.Postgresql;

var builder = WebApplication.CreateBuilder(args);

builder.Host.UseSerilog((context, services, configuration) =>
    configuration
        .ReadFrom.Configuration(context.Configuration)
        .ReadFrom.Services(services)
        .Enrich.FromLogContext()
        .WriteTo.Console());

var connectionString = builder.Configuration.GetConnectionString("DefaultConnection")
    ?? "Host=localhost;Port=5432;Database=saas_platform;Username=saas_app_user;Password=app_user_dev_password";

var migratorConnectionString = builder.Configuration.GetConnectionString("MigratorConnection")
    ?? "Host=localhost;Port=5432;Database=saas_platform;Username=saas_migrator;Password=migrator_dev_password";

var jwtOptions = builder.Configuration.GetSection("Jwt").Get<JwtOptions>() ?? new JwtOptions();
var smtpOptions = builder.Configuration.GetSection("Smtp").Get<SmtpOptions>() ?? new SmtpOptions();

builder.Services.AddSingleton(jwtOptions);
builder.Services.AddSingleton(smtpOptions);
builder.Services.AddSingleton<TokenService>();
builder.Services.AddScoped<IAuthPasswordService, AuthPasswordService>();

// Release 2 Services
builder.Services.AddHybridCache();
builder.Services.AddSingleton(builder.Configuration.GetSection("Billing").Get<BillingProviderOptions>() ?? new BillingProviderOptions());
builder.Services.AddSingleton<IBillingProvider, StripeBillingProvider>();
builder.Services.AddSingleton<IBillingProvider, RazorpayBillingProvider>();
builder.Services.AddScoped<BillingWebhookProcessor>();
builder.Services.AddScoped<IQuotaService, QuotaService>();
builder.Services.AddScoped<FeatureFlagService>();

builder.Services.AddScoped<TenantContext>();
builder.Services.AddScoped<ITenantContext>(sp => sp.GetRequiredService<TenantContext>());
builder.Services.AddScoped<TenantTransactionInterceptor>();
builder.Services.AddScoped<TenantSequenceService>();

builder.Services.AddDbContext<AppDbContext>((sp, options) =>
{
    options.UseNpgsql(connectionString);
    options.AddInterceptors(sp.GetRequiredService<TenantTransactionInterceptor>());
});

builder.Services.AddValidatorsFromAssemblyContaining<SignupValidator>();

builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.MapInboundClaims = false;
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidIssuer = jwtOptions.Issuer,
            ValidateAudience = true,
            ValidAudience = jwtOptions.Audience,
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtOptions.SigningKey)),
            ValidateLifetime = true,
            ClockSkew = TimeSpan.FromSeconds(15)
        };
    });

builder.Services.AddAuthorization();

builder.Services.AddCors(options =>
{
    options.AddDefaultPolicy(policy =>
    {
        var origin = builder.Configuration["FrontendUrl"] ?? "http://localhost:3000";
        policy.WithOrigins(origin)
            .AllowAnyHeader()
            .AllowAnyMethod()
            .AllowCredentials();
    });
});

builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.AddPolicy("auth-ip", httpContext =>
        RateLimitPartition.GetFixedWindowLimiter(
            httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = 60,
                Window = TimeSpan.FromMinutes(1)
            }));
});

builder.Host.UseWolverine(opts =>
{
    opts.PersistMessagesWithPostgresql(migratorConnectionString, "wolverine");
});

builder.Services.AddExceptionHandler<GlobalExceptionHandler>();
builder.Services.AddProblemDetails();
builder.Services.AddOpenApi();
builder.Services.AddHealthChecks();

builder.Services.AddOpenTelemetry()
    .ConfigureResource(resource => resource.AddService("SaaS.Api"))
    .WithTracing(tracing => tracing.AddAspNetCoreInstrumentation());

var app = builder.Build();

app.UseExceptionHandler();
app.UseStatusCodePages();
app.UseCors();
app.UseRateLimiter();
app.UseMiddleware<CsrfProtectionMiddleware>();
app.UseAuthentication();
app.UseAuthorization();
app.UseMiddleware<TenantResolutionMiddleware>();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
    app.MapScalarApiReference();
}

app.MapHealthChecks("/health/live", new HealthCheckOptions { Predicate = _ => false });
app.MapHealthChecks("/health/ready");

app.MapAuthEndpoints();
app.MapUsersEndpoints();
app.MapOrganizationsEndpoints();
app.MapScopesEndpoints();
app.MapMembersAndInvitationsEndpoints();
app.MapRbacEndpoints();
app.MapAuditLogsEndpoints();
app.MapBillingEndpoints();
app.MapUsageEndpoints();
app.MapFeatureFlagsEndpoints();
app.MapNotificationsEndpoints();

// Apply EF Core migrations (as saas_migrator) and sync PermissionCatalog on startup when DB is reachable
using (var scope = app.Services.CreateScope())
{
    try
    {
        await DatabaseMigrator.MigrateAndSeedAsync(migratorConnectionString);
    }
    catch (Exception ex)
    {
        app.Logger.LogWarning(ex, "Skipped startup migration/seed (database not initialized yet).");
    }
}

app.Run();

public partial class Program;
