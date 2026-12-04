using System.Reflection;
using DbUp;
using DbUp.Helpers;
using Microsoft.Extensions.Configuration;

var configuration = new ConfigurationBuilder().AddEnvironmentVariables().Build();
var connectionString = args.FirstOrDefault(a => !a.StartsWith("--", StringComparison.Ordinal))
    ?? configuration.GetConnectionString("Default");

if (string.IsNullOrWhiteSpace(connectionString))
{
    Console.Error.WriteLine("Connection string is missing: pass it as the first argument or set ConnectionStrings__Default.");
    return 1;
}

EnsureDatabase.For.SqlDatabase(connectionString);

var builder = DeployChanges.To
    .SqlDatabase(connectionString)
    .WithScriptsEmbeddedInAssembly(Assembly.GetExecutingAssembly())
    .LogToConsole();

// --no-journal replays every script, which proves they are idempotent
if (args.Contains("--no-journal"))
{
    builder = builder.JournalTo(new NullJournal());
}

var result = builder.Build().PerformUpgrade();
if (!result.Successful)
{
    Console.Error.WriteLine(result.Error);
    return 1;
}

Console.WriteLine("Database is up to date.");
return 0;
