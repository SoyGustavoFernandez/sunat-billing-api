using PdfSharp.Drawing;
using QRCoder;

namespace SunatBilling.Infrastructure.Pdf;

// QR with error correction Q as SUNAT asks, quiet zone included
internal sealed class QrImage : IDisposable
{
    private readonly QRCodeData _data;

    public QrImage(string content)
    {
        using var generator = new QRCodeGenerator();
        _data = generator.CreateQrCode(content, QRCodeGenerator.ECCLevel.Q, forceUtf8: true);
    }

    public int Modules => _data.ModuleMatrix.Count;

    public void Draw(XGraphics graphics, double x, double y, double size, int pixelsPerModule)
    {
        // BMP because PDFsharp cannot load the 1-bit PNG of QRCoder
        using var code = new BitmapByteQRCode(_data);
        using var stream = new MemoryStream(code.GetGraphic(pixelsPerModule));
        using var image = XImage.FromStream(stream);

        // Smoothing would blur the module edges on screen and on paper
        image.Interpolate = false;
        graphics.DrawImage(image, x, y, size, size);
    }

    public void Dispose() => _data.Dispose();
}
