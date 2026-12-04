using Microsoft.Extensions.Options;
using SunatBilling.Application.Abstractions;
using SunatBilling.Application.Options;
using SunatBilling.Application.Services;

namespace SunatBilling.Application.Features.Tenants;

public sealed class UpdateCertificateCommandHandler(
    IApplicationDbContext db,
    ITenantContext tenantContext,
    ICertificateLoader certificates,
    TenantSecrets secrets,
    ISeriesNumberAllocator numbers,
    ITransactionLock locks,
    IOptions<CertificateOptions> certificateOptions,
    TimeProvider time) : IRequestHandler<UpdateCertificateCommand, Result<CertificateResponse>>
{
    public async Task<Result<CertificateResponse>> Handle(UpdateCertificateCommand request, CancellationToken cancellationToken)
    {
        var pfx = PfxDecoder.Decode(request.PfxBase64);
        if (pfx.IsFailure)
        {
            return pfx.Error;
        }

        var info = certificates.Inspect(pfx.Value, request.Password);
        if (info.IsFailure)
        {
            return info.Error;
        }

        var tenantId = tenantContext.TenantId;
        var ruc = await db.Tenants.Where(t => t.Id == tenantId).Select(t => t.Ruc).SingleAsync(cancellationToken);
        if (CertificateRucRule.Check(info.Value, ruc, certificateOptions.Value) is { } mismatch)
        {
            return mismatch;
        }

        await using var transaction = await db.BeginTransactionAsync(cancellationToken);

        // Two replacements at once would leave two active certificates
        await locks.AcquireAsync(tenantId, "certificate", cancellationToken);
        var active = await db.TenantCertificates.Where(c => c.IsActive).ToListAsync(cancellationToken);
        active.ForEach(c => c.IsActive = false);
        await db.SaveChangesAsync(cancellationToken);

        db.TenantCertificates.Add(secrets.CreateCertificate(tenantContext.TenantId, pfx.Value, request.Password, info.Value));
        await CredentialErrorRequeuer.RequeueAsync(db, numbers, tenantContext.TenantId, time, cancellationToken);
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return new CertificateResponse(info.Value.Thumbprint, info.Value.Subject, info.Value.NotAfter);
    }
}
