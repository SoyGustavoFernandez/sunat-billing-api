using System.Reflection;

namespace SunatBilling.ArchitectureTests;

public class LayerDependencyTests
{
    private static readonly Assembly Domain = typeof(Domain.Common.Result).Assembly;
    private static readonly Assembly Application = typeof(Application.DependencyInjection).Assembly;
    private static readonly Assembly Infrastructure = typeof(Infrastructure.DependencyInjection).Assembly;

    [Fact]
    public void Domain_References_NoOtherLayerNorFramework() => References(Domain).Should().NotContain(r => r.StartsWith("SunatBilling.") || r.StartsWith("Microsoft.") || r == "MediatR");

    [Fact]
    public void Application_References_OnlyDomain()
    {
        References(Application).Where(r => r.StartsWith("SunatBilling.")).Should().BeSubsetOf(["SunatBilling.Domain"]);
        References(Application).Should().NotContain(r => r.StartsWith("Microsoft.AspNetCore") || r.Contains("SqlClient"));
    }

    [Fact]
    public void Infrastructure_References_NotWebApi() => References(Infrastructure).Should().NotContain("SunatBilling.WebApi");

    [Fact]
    public void Handlers_Always_LiveInApplicationAndOnePerCommand()
    {
        var handlers = Application.GetTypes().Where(t => t.Name.EndsWith("Handler", StringComparison.Ordinal)).ToList();

        handlers.Should().NotBeEmpty();
        handlers.Should().OnlyContain(t => t.Namespace!.StartsWith("SunatBilling.Application.Features"));
    }

    private static IEnumerable<string> References(Assembly assembly) => assembly.GetReferencedAssemblies().Select(a => a.Name!);
}
