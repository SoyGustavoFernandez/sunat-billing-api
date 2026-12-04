using System.Reflection;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Storage;

namespace SunatBilling.Infrastructure.Persistence;

public sealed class AppDbContext(DbContextOptions<AppDbContext> options, ITenantContext tenantContext)
    : DbContext(options), IApplicationDbContext
{
    public DbSet<Tenant> Tenants => Set<Tenant>();
    public DbSet<TenantCredential> TenantCredentials => Set<TenantCredential>();
    public DbSet<TenantCertificate> TenantCertificates => Set<TenantCertificate>();
    public DbSet<ApiKey> ApiKeys => Set<ApiKey>();
    public DbSet<Document> Documents => Set<Document>();
    public DbSet<VoidBatch> VoidBatches => Set<VoidBatch>();
    public DbSet<VoidBatchItem> VoidBatchItems => Set<VoidBatchItem>();
    public DbSet<DocumentFile> DocumentFiles => Set<DocumentFile>();
    public DbSet<SubmissionLog> SubmissionLogs => Set<SubmissionLog>();
    public DbSet<WebhookEndpoint> WebhookEndpoints => Set<WebhookEndpoint>();
    public DbSet<WebhookDelivery> WebhookDeliveries => Set<WebhookDelivery>();

    // Read by the query filters on every execution
    private Guid CurrentTenantId => tenantContext.TenantId;

    public Task<IDbContextTransaction> BeginTransactionAsync(CancellationToken cancellationToken) =>
        Database.BeginTransactionAsync(cancellationToken);

    public void Reset() => ChangeTracker.Clear();

    public override Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        GuardTenant();
        return base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
    }

    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        GuardTenant();
        return base.SaveChanges(acceptAllChangesOnSuccess);
    }

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        configurationBuilder.Properties<decimal>().HavePrecision(18, 2);
        configurationBuilder.Properties<Enum>().HaveConversion<string>();
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Tenant>().ToTable("Tenants").Property(x => x.Id).ValueGeneratedNever();
        modelBuilder.Entity<TenantCredential>(b =>
        {
            b.ToTable("TenantCredentials").HasKey(x => x.TenantId);
            b.Property(x => x.TenantId).ValueGeneratedNever();
        });
        modelBuilder.Entity<TenantCertificate>().ToTable("TenantCertificates").Property(x => x.Id).ValueGeneratedNever();
        modelBuilder.Entity<ApiKey>().ToTable("ApiKeys").Property(x => x.Id).ValueGeneratedNever();
        modelBuilder.Entity<Document>(b => ConfigureSubmission(b.ToTable("Documents")));
        modelBuilder.Entity<VoidBatch>(b =>
        {
            ConfigureSubmission(b.ToTable("VoidBatches"));
            b.HasMany(x => x.Items).WithOne().HasForeignKey(x => x.VoidBatchId).OnDelete(DeleteBehavior.NoAction);
        });
        modelBuilder.Entity<VoidBatchItem>().ToTable("VoidBatchItems").HasKey(x => new { x.VoidBatchId, x.DocumentId });
        modelBuilder.Entity<DocumentFile>().ToTable("DocumentFiles").Property(x => x.Id).ValueGeneratedNever();
        modelBuilder.Entity<SubmissionLog>().ToTable("SubmissionLogs");
        modelBuilder.Entity<WebhookEndpoint>().ToTable("WebhookEndpoints").Property(x => x.Id).ValueGeneratedNever();
        modelBuilder.Entity<WebhookDelivery>().ToTable("WebhookDeliveries").Property(x => x.Id).ValueGeneratedNever();
        ConfigureInsertOrder(modelBuilder);

#pragma warning disable S3011 // Own private generic method, invoked once per tenant owned entity
        var apply = typeof(AppDbContext).GetMethod(nameof(ApplyTenantFilter), BindingFlags.Instance | BindingFlags.NonPublic)!;
#pragma warning restore S3011
        foreach (var type in modelBuilder.Model.GetEntityTypes().Select(e => e.ClrType).Where(t => typeof(ITenantOwned).IsAssignableFrom(t)).ToList())
        {
            apply.MakeGenericMethod(type).Invoke(this, [modelBuilder]);
        }
    }

    // Foreign keys without navigations so EF inserts principals first
    private static void ConfigureInsertOrder(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<TenantCredential>().HasOne<Tenant>().WithOne().HasForeignKey<TenantCredential>(x => x.TenantId).OnDelete(DeleteBehavior.NoAction);
        modelBuilder.Entity<TenantCertificate>().HasOne<Tenant>().WithMany().HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.NoAction);
        modelBuilder.Entity<ApiKey>().HasOne<Tenant>().WithMany().HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.NoAction);
        modelBuilder.Entity<DocumentFile>().HasOne<Document>().WithMany().HasForeignKey(x => x.DocumentId).OnDelete(DeleteBehavior.NoAction);
        modelBuilder.Entity<DocumentFile>().HasOne<VoidBatch>().WithMany().HasForeignKey(x => x.VoidBatchId).OnDelete(DeleteBehavior.NoAction);
        modelBuilder.Entity<WebhookDelivery>().HasOne<WebhookEndpoint>().WithMany().HasForeignKey(x => x.EndpointId).OnDelete(DeleteBehavior.NoAction);
    }

    private static void ConfigureSubmission<T>(EntityTypeBuilder<T> builder)
        where T : SubmissionItem
    {
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.RowVersion).IsRowVersion();
    }

    private void ApplyTenantFilter<T>(ModelBuilder modelBuilder)
        where T : class, ITenantOwned => modelBuilder.Entity<T>().HasQueryFilter(e => e.TenantId == CurrentTenantId);

    private void GuardTenant()
    {
        var foreign = ChangeTracker.Entries<ITenantOwned>()
            .Any(e => e.State is EntityState.Added or EntityState.Modified or EntityState.Deleted && e.Entity.TenantId != CurrentTenantId);
        if (foreign)
        {
            throw new InvalidOperationException("Cross tenant write rejected.");
        }
    }
}
