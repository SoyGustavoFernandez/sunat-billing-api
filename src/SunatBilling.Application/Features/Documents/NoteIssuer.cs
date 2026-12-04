using Microsoft.Extensions.Options;
using SunatBilling.Application.Abstractions;
using SunatBilling.Application.Common;
using SunatBilling.Application.Options;
using SunatBilling.Application.Services;
using SunatBilling.Domain.Taxes;

namespace SunatBilling.Application.Features.Documents;

// Shared flow of credit and debit notes
public class NoteIssuer(
    DocumentIssuer issuer,
    IApplicationDbContext db,
    IOptions<SunatOptions> sunatOptions,
    TimeProvider time)
{
    public async Task<Result<IssueDocumentResult>> IssueAsync(NoteRequest request, string documentType, CancellationToken cancellationToken)
    {
        var hash = Hashing.OfRequest<object>(new { documentType, request = (object)request });
        var reference = request.AffectedDocument!;
        var affected = await db.Documents.AsNoTracking().SingleOrDefaultAsync(
            d => d.DocumentType == reference.DocumentType && d.Series == reference.Series && d.Number == reference.Number,
            cancellationToken);
        if (affected is null)
        {
            return Error.Unprocessable("Document.Affected.NotFound", "The affected document does not exist.");
        }

        var original = Json.Deserialize<DocumentContent>(affected.PayloadJson);
        var rate = sunatOptions.Value.IgvRate;
        var correction = NoteReasons.CorrectsInstallments(request);
        var installments = correction
            ? request.PaymentTerms!.Installments!.Select(i => new Installment(i.Amount, i.DueDate)).ToList()
            : [];
        if (correction && ValidateCorrection(original, installments) is { } refused)
        {
            return refused;
        }

        var refusal = await FiscalBranchRule.CheckAsync(
            db, issuer.TenantId, request.Branch?.EstablishmentCode, request.Branch?.Address, cancellationToken)
            ?? CheckInheritedCode(request.Branch, original);

        var pricesIncludeIgv = correction ? original.PricesIncludeIgv : request.PricesIncludeIgv!.Value;
        var lines = correction
            ? [ZeroLine(original, request.Reason.Trim(), rate)]
            : LineFactory.Create(request.Lines!, pricesIncludeIgv, rate);
        var draft = new DocumentContent
        {
            DocumentType = documentType,
            Series = request.Series,
            Number = request.Number ?? 0,
            IssueDate = request.IssueDate,
            IssueTime = request.IssueTime ?? TimeOnly.FromDateTime(time.LimaNow()),
            Currency = original.Currency,
            EstablishmentCode = request.Branch?.EstablishmentCode ?? original.EstablishmentCode,
            PricesIncludeIgv = pricesIncludeIgv,
            IgvRate = rate,
            Customer = original.Customer,
            Lines = lines,
            Totals = TaxCalculator.Totals(lines.Select(l => l.Amounts).ToList()),
            Installments = installments,
            Branch = BranchFactory.Create(request.Branch) ?? original.Branch,
            Note = new NoteInfo(affected.DocumentType, affected.Series, affected.Number, request.ReasonCode, request.Reason.Trim())
        };

        return await issuer.IssueAsync(new DocumentDraft(request.ExternalId, hash, request.Number, draft, affected.Id, refusal), cancellationToken);
    }

    // Another address can not silently take the annex code of the affected document
    private static Error? CheckInheritedCode(BranchRequest? branch, DocumentContent original)
    {
        if (branch is not { EstablishmentCode: null } || string.IsNullOrWhiteSpace(branch.Address)
            || original.EstablishmentCode == EstablishmentCodes.Main
            || (original.Branch?.Address is { } known && EstablishmentCodes.IsSameAddress(branch.Address, known)))
        {
            return null;
        }

        return Error.Validation(
            "Document.Branch.EstablishmentCode.Required",
            "The address differs from the affected document, send branch.establishmentCode of this branch.");
    }

    // The same limits SUNAT applies against the invoice being corrected, not against the note
    private static Error? ValidateCorrection(DocumentContent invoice, IReadOnlyList<Installment> installments)
    {
        if (invoice.Installments.Count == 0)
        {
            return Error.Unprocessable("Document.Affected.NotOnCredit", "Only an invoice issued on credit has installments to correct.");
        }

        return installments.Sum(i => i.Amount) > invoice.Totals.TotalAmount || installments.Any(i => i.DueDate <= invoice.IssueDate)
            ? Error.Validation("Document.PaymentTerms.Invalid", "Installments exceed the invoice total or are not due after its issue date.")
            : null;
    }

    // SUNAT wants a line and a zero total, so the line keeps the tax type of the invoice with no amounts
    private static DocumentLine ZeroLine(DocumentContent invoice, string reason, decimal rate)
    {
        var taxType = invoice.Lines.Select(l => l.Amounts.TaxType).FirstOrDefault(t => t != TaxType.Free, TaxType.Taxed);
        return new DocumentLine
        {
            Description = reason,
            UnitCode = "ZZ",
            Amounts = TaxCalculator.Calculate(new LineInput(1m, 0m, 0m, taxType), invoice.PricesIncludeIgv, rate)
        };
    }
}
