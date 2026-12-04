using SunatBilling.Domain.Entities;
using SunatBilling.Domain.Enums;
using SunatBilling.Domain.Sunat;
using SunatBilling.Domain.Taxes;

namespace SunatBilling.UnitTests;

public class DomainStateTests
{
    private static readonly DateTime Now = new(2026, 12, 3, 15, 0, 0, DateTimeKind.Utc);

    private static Document InStatus(DocumentStatus status)
    {
        var document = new Document
        {
            DocumentType = "01",
            Series = "F001",
            Currency = "PEN",
            CustomerDocType = "6",
            CustomerDocNumber = "20123456786",
            CustomerName = "CLIENTE",
            PayloadJson = "{}",
            DigestValue = "x"
        };
        document.Claim(Guid.NewGuid(), Now, TimeSpan.FromMinutes(2));
        switch (status)
        {
            case DocumentStatus.Pending: document.MarkRetry(null, null, Now); break;
            case DocumentStatus.Accepted: document.MarkAccepted("0", null, null, Now); break;
            case DocumentStatus.Rejected: document.MarkRejected("2000", null, null); break;
            case DocumentStatus.Error: document.MarkError(ErrorCategory.Content, "0151", null); break;
            case DocumentStatus.NeedsReview: document.MarkNeedsReview(ErrorCategory.Internal, "1033", null); break;
            case DocumentStatus.Voiding: document.MarkAccepted("0", null, null, Now); document.StartVoiding(); break;
            case DocumentStatus.Voided: document.MarkAccepted("0", null, null, Now); document.StartVoiding(); document.MarkVoided(); break;
        }

        document.Status.Should().Be(status);
        return document;
    }

    [Fact]
    public void Transitions_EveryStateAndAction_OnlyTheListedOnesSucceed()
    {
        var actions = new Dictionary<string, (Func<Document, bool> Run, DocumentStatus[] From)>
        {
            ["accept"] = (d => d.MarkAccepted("0", null, null, Now).IsSuccess, [DocumentStatus.Sending, DocumentStatus.Pending]),
            ["reject"] = (d => d.MarkRejected("2000", null, null).IsSuccess, [DocumentStatus.Sending, DocumentStatus.Pending]),
            ["retry"] = (d => d.MarkRetry(null, null, Now).IsSuccess, [DocumentStatus.Sending, DocumentStatus.Pending]),
            ["error"] = (d => d.MarkError(ErrorCategory.Content, null, null).IsSuccess, [DocumentStatus.Sending, DocumentStatus.Pending]),
            ["review"] = (d => d.MarkNeedsReview(ErrorCategory.Internal, null, null).IsSuccess, [DocumentStatus.Sending, DocumentStatus.Pending]),
            ["requeue"] = (d => d.Requeue(Now).IsSuccess, [DocumentStatus.Error]),
            ["startVoid"] = (d => d.StartVoiding().IsSuccess, [DocumentStatus.Accepted]),
            ["voided"] = (d => d.MarkVoided().IsSuccess, [DocumentStatus.Voiding]),
            ["revertVoid"] = (d => d.RevertVoiding().IsSuccess, [DocumentStatus.Voiding])
        };

        foreach (var status in Enum.GetValues<DocumentStatus>())
        {
            foreach (var (name, action) in actions)
            {
                var document = InStatus(status);

                var succeeded = action.Run(document);

                succeeded.Should().Be(action.From.Contains(status), $"{name} from {status}");
                if (!succeeded)
                {
                    document.Status.Should().Be(status);
                }
            }
        }
    }

    [Fact]
    public void VoidBatch_AfterTicket_RetriesStayQueryingAndNeverSendAgain()
    {
        var batch = new VoidBatch { Identifier = "RA-20261203-1", Items = [new VoidBatchItem { Reason = "ERROR", IsActive = true }] };
        batch.Claim(Guid.NewGuid(), Now, TimeSpan.FromMinutes(2));
        batch.MarkTicket("123", Now, Now);

        batch.Claim(Guid.NewGuid(), Now, TimeSpan.FromMinutes(2));
        batch.Status.Should().Be(VoidBatchStatus.AwaitingTicket);
        batch.MarkRetry("98", null, Now);
        batch.Status.Should().Be(VoidBatchStatus.AwaitingTicket);

        batch.MarkRejected("99", null, null).IsSuccess.Should().BeTrue();
        batch.IsActive.Should().BeFalse();
        batch.Items.Should().OnlyContain(i => !i.IsActive);
        batch.MarkAccepted("0", null, null).IsFailure.Should().BeTrue();
    }

    [Theory]
    [InlineData("0", SunatOutcome.Accepted)]
    [InlineData("4000", SunatOutcome.AlreadyRegistered)]
    [InlineData("4001", SunatOutcome.Accepted)]
    [InlineData("1033", SunatOutcome.AlreadyRegistered)]
    [InlineData("0100", SunatOutcome.Retry)]
    [InlineData("0102", SunatOutcome.Credentials)]
    [InlineData("0151", SunatOutcome.Content)]
    [InlineData("2335", SunatOutcome.Rejected)]
    [InlineData("3999", SunatOutcome.Rejected)]
    [InlineData("", SunatOutcome.Unknown)]
    [InlineData(null, SunatOutcome.Unknown)]
    [InlineData("abc", SunatOutcome.Unknown)]
    [InlineData("-5", SunatOutcome.Unknown)]
    public void Classify_Code_ReturnsItsOutcome(string? code, SunatOutcome expected) =>
        SunatFaultClassifier.Classify(code).Should().Be(expected);

    [Fact]
    public void FileNames_DocumentAndBatch_FollowTheSunatPattern()
    {
        SunatFileNames.Document("20000000001", "01", "F001", 7).Should().Be("20000000001-01-F001-7");
        SunatFileNames.Document("20000000001", "03", "B001", 99_999_999).Should().Be("20000000001-03-B001-99999999");
        SunatFileNames.Batch("20000000001", "RA-20261203-1").Should().Be("20000000001-RA-20261203-1");
        SunatFileNames.Batch("20000000001", "RC-20261203-12").Should().Be("20000000001-RC-20261203-12");
    }

    [Theory]
    [InlineData("1.00", "SON UNO CON 00/100 SOLES")]
    [InlineData("100.99", "SON CIEN CON 99/100 SOLES")]
    [InlineData("1000000.00", "SON UN MILLON CON 00/100 SOLES")]
    [InlineData("31000000.05", "SON TREINTA Y UN MILLONES CON 05/100 SOLES")]
    [InlineData("0.01", "SON CERO CON 01/100 SOLES")]
    public void AmountInWords_Boundaries_AreSpelled(string amount, string expected) =>
        AmountInWords.Convert(decimal.Parse(amount, System.Globalization.CultureInfo.InvariantCulture), "PEN").Should().Be(expected);
}
