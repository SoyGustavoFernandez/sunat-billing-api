using FluentValidation;
using SunatBilling.Application.Common;

namespace SunatBilling.Application.Features.Documents;

public sealed class IssueInvoiceCommandValidator : AbstractValidator<IssueInvoiceCommand>
{
    public IssueInvoiceCommandValidator()
    {
        RuleFor(x => x.ExternalId).NotEmpty().MaximumLength(64).Matches(@"^[\x20-\x7E]+\z").WithErrorCodeForChain("Document.ExternalId.Invalid");
        RuleFor(x => x.DocumentType).Must(t => t is "01" or "03").WithErrorCode("Document.DocumentType.Invalid");
        RuleFor(x => x.Series)
            .Must((c, s) => s is not null && System.Text.RegularExpressions.Regex.IsMatch(s, c.DocumentType == "01" ? @"^F[A-Z0-9]{3}\z" : @"^B[A-Z0-9]{3}\z", default, TimeSpan.FromSeconds(1)))
            .WithErrorCode("Document.Series.Invalid");
        RuleFor(x => x.Number).InclusiveBetween(1, 99_999_999).WithErrorCode("Document.Number.Invalid");
        RuleFor(x => x.IssueDate).NotEqual(default(DateOnly)).WithErrorCode("Document.IssueDate.Invalid");
        RuleFor(x => x.Currency).Must(c => c is null or "PEN" or "USD").WithErrorCode("Document.Currency.Invalid");
        RuleFor(x => x.ExchangeRate)
            .Must(IsValidExchangeRate)
            .WithErrorCode("Document.ExchangeRate.Invalid");
        RuleFor(x => x.EstablishmentCode).Matches(@"^[0-9]{4}\z").WithErrorCode("Document.EstablishmentCode.Invalid");
        RuleFor(x => x.PricesIncludeIgv).NotNull().WithErrorCode("Document.PricesIncludeIgv.Required");

        RuleFor(x => x.Customer).NotNull().When(x => x.DocumentType == "01").WithErrorCodeForChain("Document.Customer.Required");
        When(x => x.Customer is not null, () =>
        {
            RuleFor(x => x.Customer!.DocumentType)
                .Must((c, t) => c.DocumentType == "01" ? t == "6" : t is "-" or "0" or "1" or "4" or "6" or "7")
                .WithErrorCode("Document.Customer.DocumentType.Invalid");
            RuleFor(x => x.Customer!.DocumentNumber)
                .Must((c, n) => IsValidNumber(c.Customer!.DocumentType, n))
                .WithErrorCode("Document.Customer.DocumentNumber.Invalid");
            RuleFor(x => x.Customer!.Name).NotEmpty().MaximumLength(200).Must(XmlText.IsName).WithErrorCodeForChain("Document.Customer.Name.Invalid");
            RuleFor(x => x.Customer!.Address).MaximumLength(200).Must(XmlText.IsSingleLine).WithErrorCodeForChain("Document.Customer.Address.Invalid");
        });

        RuleFor(x => x.PaymentTerms)
            .Must((c, p) => p is null || p.Type == "cash" || (p.Type == "credit" && c.DocumentType == "01" && p.Installments is { Count: > 0 and <= 36 }))
            .WithErrorCode("Document.PaymentTerms.Invalid");
        RuleFor(x => x.PaymentTerms)
            .Must((c, p) => p?.Type != "credit" || p.Installments is null || p.Installments.All(i => i is not null && IsValidAmount(i.Amount) && i.DueDate > c.IssueDate))
            .WithErrorCode("Document.PaymentTerms.Invalid");

        RuleFor(x => x.Branch!).SetValidator(new BranchRequestValidator()).When(x => x.Branch is not null);
        RuleFor(x => x.Branch).Must(SameEstablishment).WithErrorCode("Document.Branch.EstablishmentCode.Mismatch");

        RuleFor(x => x.Lines).NotEmpty().WithErrorCode("Document.Lines.Empty");
        RuleFor(x => x.Lines).Must(l => l is null || l.Count <= 500).WithErrorCode("Document.Lines.TooMany");
        RuleFor(x => x.Lines).Must(LineRequestValidator.FitsTotals).WithErrorCode("Document.Total.TooLarge");
        RuleForEach(x => x.Lines).NotNull().WithErrorCode("Document.Lines.Empty").SetValidator(new LineRequestValidator());
    }

    // Both places may carry the code, but never two different ones
    private static bool SameEstablishment(IssueInvoiceCommand command, BranchRequest? branch) =>
        branch?.EstablishmentCode is null || command.EstablishmentCode is null || branch.EstablishmentCode == command.EstablishmentCode;

    // A rate only makes sense for a foreign currency, the cap keeps the product inside decimal
    private static bool IsValidExchangeRate(IssueInvoiceCommand command, decimal? rate) =>
        rate is null || (command.Currency is not (null or "PEN") && rate is > 0 and <= 1_000_000);

    // The cap also keeps the sum of the installments inside decimal
    private static bool IsValidAmount(decimal amount) => amount is > 0 and <= LineRequestValidator.MaxTotal && decimal.Round(amount, 2) == amount;

    private static bool IsValidNumber(string? type, string? number)
    {
        if (string.IsNullOrWhiteSpace(number) || number.Length > 15)
        {
            return false;
        }

        return type switch
        {
            "6" => RucValidator.IsValid(number),
            "1" => number.Length == 8 && number.All(char.IsAsciiDigit),
            _ => number.All(c => char.IsAsciiLetterOrDigit(c) || c == '-')
        };
    }
}
