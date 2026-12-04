using Microsoft.Extensions.Options;
using SunatBilling.Application.Abstractions;
using SunatBilling.Application.Common;
using SunatBilling.Application.Options;
using SunatBilling.Application.Services;
using SunatBilling.Domain.Taxes;

namespace SunatBilling.Application.Features.Documents;

public sealed class IssueInvoiceCommandHandler(
    DocumentIssuer issuer,
    IApplicationDbContext db,
    IOptions<SunatOptions> sunatOptions,
    TimeProvider time) : IRequestHandler<IssueInvoiceCommand, Result<IssueDocumentResult>>
{
    // Receipts above this amount in soles must identify the buyer
    private const decimal AnonymousReceiptLimit = 700m;

    public async Task<Result<IssueDocumentResult>> Handle(IssueInvoiceCommand request, CancellationToken cancellationToken)
    {
        var rate = sunatOptions.Value.IgvRate;
        var pricesIncludeIgv = request.PricesIncludeIgv!.Value;
        var lines = LineFactory.Create(request.Lines!, pricesIncludeIgv, rate);
        var totals = TaxCalculator.Totals(lines.Select(l => l.Amounts).ToList());

        var anonymous = request.Customer is null || request.Customer.DocumentType == "-" || request.Customer.DocumentNumber.All(c => c is '0' or '-');
        // Without an exchange rate a foreign amount can not be compared with the limit, so the buyer is required
        var inSoles = (request.Currency ?? "PEN") == "PEN" ? totals.TotalAmount : totals.TotalAmount * request.ExchangeRate;
        if (request.DocumentType == DocumentTypes.Receipt && anonymous && (inSoles is null || inSoles > AnonymousReceiptLimit))
        {
            return Error.Validation(
                "Document.Customer.Required",
                "The buyer must be identified above S/ 700.00, a foreign currency also needs exchangeRate to stay anonymous.");
        }

        var installments = request.PaymentTerms?.Type == "credit"
            ? request.PaymentTerms.Installments!.Select(i => new Installment(i.Amount, i.DueDate)).ToList()
            : [];
        if (installments.Sum(i => i.Amount) > totals.TotalAmount)
        {
            return Error.Validation("Document.PaymentTerms.Invalid", "Installments exceed the document total.");
        }

        var customer = request.Customer is null
            ? new Customer("0", "00000000", "CLIENTES VARIOS", null)
            : new Customer(request.Customer.DocumentType, request.Customer.DocumentNumber, request.Customer.Name.Trim(), request.Customer.Address?.Trim());
        // The issuer decides, an exact replay is answered even if its document predates the rule
        var declared = request.Branch?.EstablishmentCode ?? request.EstablishmentCode;
        var refusal = await FiscalBranchRule.CheckAsync(db, issuer.TenantId, declared, request.Branch?.Address, cancellationToken);

        var establishment = declared ?? await db.Tenants
            .Select(t => new { t.Id, t.EstablishmentCode })
            .Where(t => t.Id == issuer.TenantId)
            .Select(t => t.EstablishmentCode)
            .SingleAsync(cancellationToken);

        var draft = new DocumentContent
        {
            DocumentType = request.DocumentType,
            Series = request.Series,
            Number = request.Number ?? 0,
            IssueDate = request.IssueDate,
            IssueTime = request.IssueTime ?? TimeOnly.FromDateTime(time.LimaNow()),
            Currency = request.Currency ?? "PEN",
            EstablishmentCode = establishment,
            PricesIncludeIgv = pricesIncludeIgv,
            IgvRate = rate,
            Customer = customer,
            Lines = lines,
            Totals = totals,
            Installments = installments,
            Branch = BranchFactory.Create(request.Branch)
        };

        return await issuer.IssueAsync(
            new DocumentDraft(request.ExternalId, Hashing.OfRequest(request), request.Number, draft, null, refusal), cancellationToken);
    }
}
