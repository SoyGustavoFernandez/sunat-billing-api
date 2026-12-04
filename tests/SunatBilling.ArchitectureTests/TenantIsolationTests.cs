using Microsoft.EntityFrameworkCore;
using SunatBilling.Domain.Entities;
using SunatBilling.Infrastructure.Persistence;
using SunatBilling.Infrastructure.Security;

namespace SunatBilling.ArchitectureTests;

public class TenantIsolationTests
{
    [Fact]
    public void Model_EveryTenantOwnedEntity_HasQueryFilter()
    {
        using var context = Create();

        var owned = context.Model.GetEntityTypes().Where(e => typeof(ITenantOwned).IsAssignableFrom(e.ClrType)).ToList();

        owned.Should().NotBeEmpty();
        owned.Should().OnlyContain(e => e.GetDeclaredQueryFilters().Count > 0);
    }

    [Fact]
    public void Model_EveryEntityWithTenantId_IsTenantOwned()
    {
        using var context = Create();

        var unguarded = context.Model.GetEntityTypes()
            .Where(e => e.FindProperty("TenantId") is not null && !typeof(ITenantOwned).IsAssignableFrom(e.ClrType));

        unguarded.Should().BeEmpty();
    }

    // The connection is never opened, only the model is built
    private static AppDbContext Create() =>
        new(new DbContextOptionsBuilder<AppDbContext>().UseSqlServer("Server=none").Options, new TenantContext());
}
