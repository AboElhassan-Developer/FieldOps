using FieldOps.IntegrationTests.Infrastructure;
using FieldOps.Modules.Identity.Infrastructure.Persistence;
using FieldOps.SharedKernel.Persistence;
using FieldOps.SharedKernel.Security;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace FieldOps.IntegrationTests.TenantIsolation;

/// <summary>
/// Verifies the shared tenant isolation and auditing building blocks (NFR-01, NFR-09) against a real database,
/// using a test-only module DbContext in its own database.
/// </summary>
public sealed class TenantIsolationTests(FieldOpsApiFactory factory) : IAsyncLifetime
{
    private const string DatabaseName = "FieldOpsIsolationTests";

    private readonly Guid _tenantA = Guid.CreateVersion7();
    private readonly Guid _tenantB = Guid.CreateVersion7();
    private readonly string _marker = Guid.NewGuid().ToString("N");
    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 3, 1, 9, 0, 0, TimeSpan.Zero));

    public async ValueTask InitializeAsync()
    {
        await using var context = CreateContext(tenantId: null);
        await context.Database.EnsureCreatedAsync(CancellationToken);
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task Queries_ReturnOnlyTheCurrentTenantsRows()
    {
        await AddProbeAsync(_tenantA);
        await AddProbeAsync(_tenantB);

        await using var context = CreateContext(_tenantA);
        var tenants = await context.Probes.Where(probe => probe.Name == _marker).Select(probe => probe.TenantId).ToListAsync(CancellationToken);

        Assert.Equal([_tenantA], tenants);
    }

    [Fact]
    public async Task LookupById_OfAnotherTenantsRow_FindsNothing()
    {
        var otherTenantsProbe = await AddProbeAsync(_tenantB);

        await using var context = CreateContext(_tenantA);

        Assert.Null(await context.Probes.FindAsync([otherTenantsProbe], CancellationToken));
        Assert.Null(await context.Probes.FirstOrDefaultAsync(probe => probe.Id == otherTenantsProbe, CancellationToken));
    }

    [Fact]
    public async Task Queries_WithoutACurrentTenant_ReturnNothing()
    {
        await AddProbeAsync(_tenantA);

        await using var context = CreateContext(tenantId: null);

        Assert.Equal(0, await context.Probes.CountAsync(probe => probe.Name == _marker, CancellationToken));
    }

    [Fact]
    public async Task IgnoringTheTenantFilterByName_ReturnsAllTenantsRows()
    {
        await AddProbeAsync(_tenantA);
        await AddProbeAsync(_tenantB);

        await using var context = CreateContext(tenantId: null);
        var count = await context.Probes
            .IgnoreQueryFilters([TenantQueryFilters.Name])
            .CountAsync(probe => probe.Name == _marker, CancellationToken);

        Assert.Equal(2, count);
    }

    [Fact]
    public async Task BulkUpdates_AreLimitedToTheCurrentTenant()
    {
        await AddProbeAsync(_tenantA);
        var otherTenantsProbe = await AddProbeAsync(_tenantB);

        await using (var context = CreateContext(_tenantA))
        {
            var updated = await context.Probes
                .Where(probe => probe.Name == _marker)
                .ExecuteUpdateAsync(setters => setters.SetProperty(probe => probe.Name, "changed"), CancellationToken);
            Assert.Equal(1, updated);
        }

        await using var tenantBContext = CreateContext(_tenantB);
        var otherTenantsName = await tenantBContext.Probes
            .Where(probe => probe.Id == otherTenantsProbe)
            .Select(probe => probe.Name)
            .SingleAsync(CancellationToken);
        Assert.Equal(_marker, otherTenantsName);
    }

    [Fact]
    public async Task Insert_AssignsTheCurrentTenant()
    {
        var id = await AddProbeAsync(_tenantA);

        await using var context = CreateContext(_tenantA);
        var stored = await context.Probes.SingleAsync(probe => probe.Id == id, CancellationToken);

        Assert.Equal(_tenantA, stored.TenantId);
    }

    [Fact]
    public async Task Insert_WithoutACurrentTenant_IsRejected()
    {
        await using var context = CreateContext(tenantId: null);
        context.Probes.Add(new IsolationProbe { Name = _marker });

        await Assert.ThrowsAsync<TenantIsolationException>(() => context.SaveChangesAsync(CancellationToken));
    }

    [Fact]
    public async Task Insert_ForAnotherTenant_IsRejected()
    {
        await using var context = CreateContext(_tenantA);
        context.Probes.Add(new IsolationProbe { Name = _marker, TenantId = _tenantB });

        await Assert.ThrowsAsync<TenantIsolationException>(() => context.SaveChangesAsync(CancellationToken));
    }

    [Fact]
    public async Task MovingARowToAnotherTenant_IsRejected()
    {
        var id = await AddProbeAsync(_tenantA);

        await using var context = CreateContext(_tenantA);
        var probe = await context.Probes.SingleAsync(p => p.Id == id, CancellationToken);
        probe.TenantId = _tenantB;

        await Assert.ThrowsAsync<TenantIsolationException>(() => context.SaveChangesAsync(CancellationToken));
    }

    [Fact]
    public async Task ChangingAnotherTenantsRow_IsRejected()
    {
        var id = await AddProbeAsync(_tenantB);

        await using var context = CreateContext(_tenantA);
        var probe = await context.Probes
            .IgnoreQueryFilters([TenantQueryFilters.Name])
            .SingleAsync(p => p.Id == id, CancellationToken);
        probe.Name = "changed";

        await Assert.ThrowsAsync<TenantIsolationException>(() => context.SaveChangesAsync(CancellationToken));
    }

    [Fact]
    public async Task Auditing_RecordsCreationAndLastModification()
    {
        var creator = Guid.CreateVersion7();
        var editor = Guid.CreateVersion7();
        var createdAt = _time.GetUtcNow();
        var id = await AddProbeAsync(_tenantA, creator);

        _time.Advance(TimeSpan.FromHours(2));
        await using (var context = CreateContext(_tenantA, editor))
        {
            var probe = await context.Probes.SingleAsync(p => p.Id == id, CancellationToken);
            probe.Name = "changed";

            // Creation details are immutable, even if code tries to change them.
            context.Entry(probe).Property(p => p.CreatedBy).CurrentValue = editor;
            await context.SaveChangesAsync(CancellationToken);
        }

        await using var verification = CreateContext(_tenantA);
        var stored = await verification.Probes.SingleAsync(p => p.Id == id, CancellationToken);
        Assert.Equal(createdAt, stored.CreatedAt);
        Assert.Equal(creator, stored.CreatedBy);
        Assert.Equal(createdAt.AddHours(2), stored.ModifiedAt);
        Assert.Equal(editor, stored.ModifiedBy);
    }

    [Fact]
    public async Task Registration_RecordsWhenTheTenantAndItsAdminWereCreated()
    {
        var before = DateTimeOffset.UtcNow.AddSeconds(-5);
        using var client = factory.CreateClient();

        var (_, account) = await TestAccounts.RegisterAsync(client, CancellationToken);

        await using var scope = factory.Services.CreateAsyncScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<IdentityModuleDbContext>();
        var tenant = await dbContext.Tenants.SingleAsync(t => t.Id == account.TenantId, CancellationToken);
        var user = await dbContext.Users.SingleAsync(u => u.Id == account.UserId, CancellationToken);

        Assert.InRange(tenant.CreatedAt, before, DateTimeOffset.UtcNow.AddSeconds(5));
        Assert.InRange(user.CreatedAt, before, DateTimeOffset.UtcNow.AddSeconds(5));
        Assert.Null(tenant.CreatedBy);
        Assert.Null(user.CreatedBy);
    }

    private static CancellationToken CancellationToken => TestContext.Current.CancellationToken;

    private async Task<Guid> AddProbeAsync(Guid tenantId, Guid? userId = null)
    {
        await using var context = CreateContext(tenantId, userId);
        var probe = new IsolationProbe { Name = _marker };
        context.Probes.Add(probe);
        await context.SaveChangesAsync(CancellationToken);
        return probe.Id;
    }

    private IsolationProbeDbContext CreateContext(Guid? tenantId, Guid? userId = null)
    {
        var tenantContext = new FixedTenantContext(tenantId);
        var options = new DbContextOptionsBuilder<IsolationProbeDbContext>()
            .UseSqlServer(factory.GetConnectionString(DatabaseName))
            .AddInterceptors(
                new TenantSaveChangesInterceptor(tenantContext),
                new AuditSaveChangesInterceptor(new FixedCurrentUser(userId, tenantId), _time))
            .Options;
        return new IsolationProbeDbContext(options, tenantContext);
    }

    private sealed class FixedTenantContext(Guid? tenantId) : ITenantContext
    {
        public Guid? TenantId => tenantId;
    }

    private sealed class FixedCurrentUser(Guid? userId, Guid? tenantId) : ICurrentUser
    {
        public bool IsAuthenticated => userId is not null;

        public Guid UserId => userId ?? throw new InvalidOperationException("No user.");

        public Guid? TenantId => tenantId;

        public IReadOnlyCollection<string> Roles => [];

        public Guid? SessionId => null;

        public bool IsInRole(string role) => false;
    }
}
