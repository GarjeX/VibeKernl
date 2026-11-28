using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using SaaS.Api.Infrastructure.Email;
using SaaS.Api.Infrastructure.Persistence;
using Shouldly;

namespace SaaS.IntegrationTests;

public sealed class Release1ApiFactory(PostgresFixture postgres) : WebApplicationFactory<Program>
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        var appUserConn = new NpgsqlConnectionStringBuilder(postgres.ConnectionString)
        {
            Username = "saas_app_user",
            Password = "app_user_dev_password"
        }.ConnectionString;

        builder.UseEnvironment("Development");
        builder.UseSetting("ConnectionStrings:MigratorConnection", postgres.ConnectionString);
        builder.UseSetting("ConnectionStrings:DefaultConnection", appUserConn);
        builder.ConfigureServices(services =>
        {
            // Disable SMTP in integration tests
            var smtpDescriptor = services.SingleOrDefault(d => d.ServiceType == typeof(SmtpOptions));
            if (smtpDescriptor is not null) services.Remove(smtpDescriptor);
            services.AddSingleton(new SmtpOptions { Enabled = false });

            // Point AppDbContext at saas_app_user on the Testcontainers PostgreSQL 18 instance
            var dbDescriptor = services.SingleOrDefault(d => d.ServiceType == typeof(DbContextOptions<AppDbContext>));
            if (dbDescriptor is not null) services.Remove(dbDescriptor);

            services.AddDbContext<AppDbContext>((sp, options) =>
            {
                options.UseNpgsql(appUserConn);
                options.AddInterceptors(sp.GetRequiredService<TenantTransactionInterceptor>());
            });
        });
    }
}
