using SaaS.Api.Infrastructure.Persistence;
using SaaS.Api.Modules.Notifications.Domain;
using SaaS.SharedKernel;

namespace SaaS.Api.Modules.Notifications.Application;

public sealed class QuotaThresholdNotificationHandler(AppDbContext db, TenantContext tenantContext)
{
    public async Task Handle(QuotaThresholdIntegrationEvent message, CancellationToken ct)
    {
        tenantContext.EnableBypassRls();
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        try
        {
            var notification = new Notification
            {
                TenantId = message.TenantId,
                Category = "quota",
                Title = $"Quota {message.ThresholdPercent}% reached for {message.MetricKey}",
                Body = $"Usage is {message.CurrentValue} of {message.LimitValue} for {message.MetricKey}."
            };
            db.Notifications.Add(notification);
            db.NotificationDeliveries.Add(new NotificationDelivery
            {
                TenantId = message.TenantId,
                NotificationId = notification.Id,
                Channel = "InApp",
                Status = "Sent"
            });

            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
        }
        finally
        {
            tenantContext.ClearBypassRls();
        }
    }
}
