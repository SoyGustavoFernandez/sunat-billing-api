namespace SunatBilling.Application.Abstractions;

public interface IPdfRenderer
{
    byte[] Render(PrintableDocument document, PdfFormat format);
}
