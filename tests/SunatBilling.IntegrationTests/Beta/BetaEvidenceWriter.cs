using System.IO.Compression;
using System.Text;

namespace SunatBilling.IntegrationTests.Beta;

// Writes what SUNAT Beta received and answered to docs/evidencia, only fictitious data
public static class BetaEvidenceWriter
{
    public static void Write(IReadOnlyList<BetaEvidence> evidence)
    {
        var folder = Path.Combine(RepositoryRoot(), "docs", "evidencia");
        Directory.CreateDirectory(folder);
        foreach (var old in Directory.GetFiles(folder, "*.xml"))
        {
            File.Delete(old);
        }

        var readme = new StringBuilder()
            .AppendLine("# Evidencia de envíos a SUNAT Beta")
            .AppendLine()
            .AppendLine("La genera la prueba `BetaIssuanceTests` con datos ficticios y un certificado autofirmado que se crea al ejecutarla.")
            .AppendLine("Para regenerarla: `SUNAT_BETA=1 dotnet test tests/SunatBilling.IntegrationTests --filter Category=SunatBeta`.");

        foreach (var item in evidence)
        {
            var name = item.FileStem;
            File.WriteAllBytes(Path.Combine(folder, $"{name}.xml"), item.SignedXml);
            var cdrName = "sin CDR";
            if (item.CdrZip is not null)
            {
                using var zip = new ZipArchive(new MemoryStream(item.CdrZip));
                var entry = zip.Entries.Single(e => e.Name.EndsWith(".xml", StringComparison.OrdinalIgnoreCase));
                cdrName = entry.Name;
                using var source = entry.Open();
                using var target = File.Create(Path.Combine(folder, cdrName));
                source.CopyTo(target);
            }

            readme.AppendLine()
                .AppendLine($"## {item.Title} {item.FullNumber}")
                .AppendLine()
                .AppendLine($"- XML firmado: `{name}.xml`")
                .AppendLine($"- CDR descomprimido: `{cdrName}`")
                .AppendLine($"- DigestValue: `{item.DigestValue}`")
                .AppendLine(item.Ticket is null ? "- Envío: sendBill" : $"- Envío: sendSummary, ticket `{item.Ticket}` consultado con getStatus")
                .AppendLine($"- Estado en la API: {item.Status}")
                .AppendLine($"- ResponseCode: {item.ResponseCode}")
                .AppendLine($"- Descripción: {item.Description}")
                .AppendLine($"- Observaciones: {(item.Notes.Length == 0 ? "ninguna" : item.Notes)}")
                .AppendLine($"- Fecha y hora (Lima): {item.SentAt:yyyy-MM-dd HH:mm:ss}");
        }

        File.WriteAllText(Path.Combine(folder, "README.md"), readme.ToString(), new UTF8Encoding(false));
    }

    private static string RepositoryRoot()
    {
        var folder = new DirectoryInfo(AppContext.BaseDirectory);
        while (folder is not null && !File.Exists(Path.Combine(folder.FullName, "SunatBilling.slnx")))
        {
            folder = folder.Parent;
        }

        return folder?.FullName ?? throw new InvalidOperationException("The repository root was not found.");
    }
}
