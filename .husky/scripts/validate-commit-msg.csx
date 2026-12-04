using System.Text.RegularExpressions;

var commitMsg = File.ReadAllText(Args[0]).Trim();
var pattern = @"^(feat|fix|docs|style|refactor|perf|test|chore|build|ci)\((domain|app|infra|api|db|test|pdf|ubl|sunat)\): .{1,}$";

if (!Regex.IsMatch(commitMsg, pattern))
{
    Console.WriteLine("ERROR: formato de mensaje de commit inválido.");
    Console.WriteLine("El formato debe ser: <tipo>(<alcance>): <descripción>, solo la línea de asunto.");
    Console.WriteLine("Tipos válidos: feat, fix, docs, style, refactor, perf, test, chore, build, ci");
    Console.WriteLine("Alcances válidos: domain, app, infra, api, db, test, pdf, ubl, sunat");
    Environment.Exit(1);
}

Environment.Exit(0);
