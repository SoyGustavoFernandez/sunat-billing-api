namespace SunatBilling.Application.Features.Documents;

internal static class BranchFactory
{
    public static Branch? Create(BranchRequest? request)
    {
        if (request is null)
        {
            return null;
        }

        var address = string.IsNullOrWhiteSpace(request.Address) ? null : request.Address.Trim();
        return new Branch(request.Name.Trim(), address);
    }
}
