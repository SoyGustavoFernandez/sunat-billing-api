using Microsoft.Extensions.Options;
using SunatBilling.Application.Abstractions;
using SunatBilling.Application.Common;
using SunatBilling.Application.Options;
using SunatBilling.Application.Services;

namespace SunatBilling.Application.Features.Tenants;

public sealed class RegisterTenantCommandHandler(
    IApplicationDbContext db,
    ITenantContext tenantContext,
    ICertificateLoader certificates,
    TenantSecrets secrets,
    IApiKeyFactory apiKeys,
    IDatabaseErrorInspector errors,
    IOptions<CertificateOptions> certificateOptions,
    TimeProvider time) : IRequestHandler<RegisterTenantCommand, Result<RegisterTenantResponse>>
{
    private static readonly Error Duplicated = Error.Conflict("Tenant.Ruc.Duplicated", "The RUC is already registered.");

    public async Task<Result<RegisterTenantResponse>> Handle(RegisterTenantCommand request, CancellationToken cancellationToken)
    {
        if (await db.Tenants.AnyAsync(t => t.Ruc == request.Ruc, cancellationToken))
        {
            return Duplicated;
        }

        var pfx = PfxDecoder.Decode(request.Certificate.PfxBase64);
        if (pfx.IsFailure)
        {
            return pfx.Error;
        }

        var info = certificates.Inspect(pfx.Value, request.Certificate.Password);
        if (info.IsFailure)
        {
            return info.Error;
        }

        if (CertificateRucRule.Check(info.Value, request.Ruc, certificateOptions.Value) is { } mismatch)
        {
            return mismatch;
        }

        var now = time.UtcNow();
        var tenantId = Guid.CreateVersion7();
        tenantContext.SetTenant(tenantId);
        var apiKey = apiKeys.Create();

        db.Tenants.Add(new Tenant
        {
            Id = tenantId,
            Ruc = request.Ruc,
            LegalName = request.LegalName.Trim(),
            TradeName = request.TradeName?.Trim(),
            Ubigeo = request.Address.Ubigeo,
            Department = request.Address.Department.Trim(),
            Province = request.Address.Province.Trim(),
            District = request.Address.District.Trim(),
            Urbanization = request.Address.Urbanization?.Trim(),
            AddressLine = request.Address.AddressLine.Trim(),
            EstablishmentCode = request.Address.EstablishmentCode ?? "0000",
            ConsultationUrl = request.ConsultationUrl,
            CreatedAt = now,
            UpdatedAt = now
        });
        db.TenantCredentials.Add(secrets.CreateCredential(tenantId, request.Sol.User, request.Sol.Password));
        db.TenantCertificates.Add(secrets.CreateCertificate(tenantId, pfx.Value, request.Certificate.Password, info.Value));
        db.ApiKeys.Add(new ApiKey
        {
            Id = Guid.CreateVersion7(),
            TenantId = tenantId,
            Prefix = apiKey.Prefix,
            KeyHash = apiKey.Hash,
            CreatedAt = now
        });

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (errors.UniqueViolation(ex) == "UX_Tenants_Ruc")
        {
            return Duplicated;
        }

        return new RegisterTenantResponse(
            tenantId,
            request.Ruc,
            apiKey.PlainText,
            new CertificateResponse(info.Value.Thumbprint, info.Value.Subject, info.Value.NotAfter),
            now);
    }
}
