using Finbuckle.MultiTenant;
using Finbuckle.MultiTenant.Abstractions;
using Microsoft.Extensions.Logging.Abstractions;
using Trislab.Framework.Shared.Multitenancy;
using Trislab.Modules.Auditing;
using Trislab.Modules.Auditing.Contracts;
using Trislab.Modules.Auditing.Persistence;
using Integration.Tests.Infrastructure;

namespace Integration.Tests.Tests.Auditing;

/// <summary>
/// An event raised before a tenant is known (a failed sign-in, a lockout) reaches the sink with a null or an
/// empty tenant id. Both go to the root tenant: an empty id used to be looked up as a tenant, not found, and
/// the security event was dropped with a warning.
/// </summary>
[Collection(TrislabCollectionDefinition.Name)]
public sealed class TenantlessAuditTests
{
    private readonly TrislabWebApplicationFactory _factory;

    public TenantlessAuditTests(TrislabWebApplicationFactory factory) => _factory = factory;

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public async Task WriteAsync_Should_StoreATenantlessEventInTheRootTenant(string? tenantId)
    {
        var sink = new SqlAuditSink(
            _factory.Services.GetRequiredService<IServiceScopeFactory>(),
            _factory.Services.GetRequiredService<IAuditSerializer>(),
            NullLogger<SqlAuditSink>.Instance);
        var now = DateTime.UtcNow;
        var envelope = new AuditEnvelope(
            Guid.NewGuid(), now, now, AuditEventType.Security, AuditSeverity.Warning,
            tenantId, userId: null, userName: "someone@example.com", traceId: null, spanId: null,
            correlationId: null, requestId: null, source: "tenantless-audit-test", AuditTag.None, new { });

        await sink.WriteAsync([envelope], CancellationToken.None);

        (await RootAuditExistsAsync(envelope.Id)).ShouldBeTrue("a tenantless event must be stored in the root tenant");
    }

    // Tenant context is an AsyncLocal, so it is set in the same method as the DbContext call.
    private async Task<bool> RootAuditExistsAsync(Guid auditId)
    {
        using var scope = _factory.Services.CreateScope();
        var root = await scope.ServiceProvider
            .GetRequiredService<IMultiTenantStore<AppTenantInfo, string>>()
            .GetAsync(MultitenancyConstants.Root.Id);
        root.ShouldNotBeNull();
        using var tenantUse = scope.ServiceProvider.GetRequiredService<ITenantAccessor>().Use(root);

        var db = scope.ServiceProvider.GetRequiredService<AuditDbContext>();
        return await db.AuditRecords.AsNoTracking().AnyAsync(a => a.Id == auditId);
    }
}
