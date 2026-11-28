using SaaS.SharedKernel;

namespace SaaS.Api.Modules.Usage.Contracts;

public interface IQuotaService
{
    Task<Result> TryConsumeAsync(Guid tenantId, string metricKey, long delta = 1, string? resourceId = null, CancellationToken ct = default);
}
