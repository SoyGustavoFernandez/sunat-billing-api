using SunatBilling.Application.Common;

namespace SunatBilling.Application.Features.Documents;

public static class SunatErrorCatalog
{
    public static ErrorDto? For(string status, string? category)
    {
        if (status is not ("Error" or "NeedsReview"))
        {
            return null;
        }

        return (status, category) switch
        {
            (_, "Credentials") => new("Sunat.Credentials.Invalid", "SUNAT rejected the SOL credentials."),
            ("Error", "Content") => new("Sunat.Content.Invalid", "SUNAT could not process the file."),
            ("Error", "Expired") => new("Sunat.Submission.Expired", "The submission deadline has passed."),
            (_, "Expired") => new("Sunat.Submission.OutcomeUnknown", "The deadline passed without knowing whether SUNAT received it."),
            _ => new("Sunat.Response.Unresolved", "SUNAT may already hold this document, review it manually.")
        };
    }

    public static SunatDto? Response(string? code, string? description, string? notesJson)
    {
        if (code is null && description is null)
        {
            return null;
        }

        IReadOnlyList<string> notes = notesJson is null ? [] : Json.Deserialize<List<string>>(notesJson);
        return new SunatDto(code, description, notes);
    }
}
