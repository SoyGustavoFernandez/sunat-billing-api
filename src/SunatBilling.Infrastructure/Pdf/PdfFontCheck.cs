using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace SunatBilling.Infrastructure.Pdf;

// Stops the start when the fonts are unusable, instead of failing on the first PDF
internal sealed class PdfFontCheck(IOptions<PdfOptions> options) : IHostedService
{
    public Task StartAsync(CancellationToken cancellationToken)
    {
        PdfRenderer.CheckFonts(options);
        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
