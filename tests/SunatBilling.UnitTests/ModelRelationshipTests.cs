using Microsoft.EntityFrameworkCore;
using SunatBilling.Domain.Entities;
using SunatBilling.Infrastructure.Persistence;
using SunatBilling.Infrastructure.Security;

namespace SunatBilling.UnitTests;

public class ModelRelationshipTests
{
    [Theory]
    [InlineData(typeof(TenantCredential), typeof(Tenant))]
    [InlineData(typeof(TenantCertificate), typeof(Tenant))]
    [InlineData(typeof(ApiKey), typeof(Tenant))]
    [InlineData(typeof(DocumentFile), typeof(Document))]
    [InlineData(typeof(DocumentFile), typeof(VoidBatch))]
    [InlineData(typeof(VoidBatchItem), typeof(VoidBatch))]
    [InlineData(typeof(WebhookDelivery), typeof(WebhookEndpoint))]
    public void Model_DependentEntity_KnowsItsPrincipalSoInsertsAreOrdered(Type dependent, Type principal)
    {
        var options = new DbContextOptionsBuilder<AppDbContext>().UseSqlServer("Server=unused").Options;
        using var db = new AppDbContext(options, new TenantContext());

        var principals = db.Model.FindEntityType(dependent)!.GetForeignKeys().Select(k => k.PrincipalEntityType.ClrType);

        principals.Should().Contain(principal);
    }
}
