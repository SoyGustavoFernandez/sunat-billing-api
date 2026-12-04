using System.IO.Compression;

namespace SunatBilling.Infrastructure.Xml;

public sealed class ZipPackager : IZipPackager
{
    private const int MaxBytes = 5 * 1024 * 1024;
    private const int MaxEntries = 5;

    public byte[] Pack(string xmlFileName, byte[] xmlContent)
    {
        using var stream = new MemoryStream();
        using (var archive = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true, StrictUtf8.Instance))
        {
            using var entry = archive.CreateEntry(xmlFileName, CompressionLevel.Optimal).Open();
            entry.Write(xmlContent);
        }

        return stream.ToArray();
    }

    public byte[] UnpackSingleXml(byte[] zipContent)
    {
        using var archive = new ZipArchive(new MemoryStream(zipContent), ZipArchiveMode.Read, leaveOpen: false, StrictUtf8.Instance);
        if (archive.Entries.Count > MaxEntries)
        {
            throw new InvalidDataException("Too many entries in the ZIP.");
        }

        // SUNAT may add an empty folder next to the XML
        var xml = archive.Entries.Where(e => e.FullName.EndsWith(".xml", StringComparison.OrdinalIgnoreCase)).ToList();
        if (xml.Count != 1)
        {
            throw new InvalidDataException("The ZIP must contain exactly one XML.");
        }

        using var source = xml[0].Open();
        using var target = new MemoryStream();
        var buffer = new byte[81920];
        int read;
        while ((read = source.Read(buffer)) > 0)
        {
            if (target.Length + read > MaxBytes)
            {
                throw new InvalidDataException("The XML inside the ZIP is too large.");
            }

            target.Write(buffer, 0, read);
        }

        return target.ToArray();
    }
}
