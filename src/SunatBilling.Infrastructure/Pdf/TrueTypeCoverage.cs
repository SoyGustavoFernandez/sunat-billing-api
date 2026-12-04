using System.Buffers.Binary;

namespace SunatBilling.Infrastructure.Pdf;

// Reads which BMP characters a TrueType font draws, from its Windows Unicode cmap (format 4)
internal static class TrueTypeCoverage
{
    // Null when the font has no such table, then nothing is filtered
    public static HashSet<int>? Read(byte[] font)
    {
        var cmap = Table(font, "cmap"u8);
        if (cmap < 0)
        {
            return null;
        }

        for (var i = 0; i < U16(font, cmap + 2); i++)
        {
            var record = cmap + 4 + (i * 8);
            var table = cmap + U32(font, record + 4);
            if (U16(font, record) == 3 && U16(font, record + 2) == 1 && U16(font, table) == 4)
            {
                return Segments(font, table);
            }
        }

        return null;
    }

    private static HashSet<int> Segments(byte[] font, int table)
    {
        var result = new HashSet<int>();
        var size = U16(font, table + 6);
        var ends = table + 14;
        var starts = ends + size + 2;
        var deltas = starts + size;
        var offsets = deltas + size;
        for (var segment = 0; segment < size; segment += 2)
        {
            var start = U16(font, starts + segment);
            var delta = U16(font, deltas + segment);
            var offset = U16(font, offsets + segment);
            for (var code = start; code <= U16(font, ends + segment) && code < 0xFFFF; code++)
            {
                var glyph = offset == 0 ? code : U16(font, offsets + segment + offset + ((code - start) * 2));
                if ((offset == 0 || glyph != 0) && ((glyph + delta) & 0xFFFF) != 0)
                {
                    result.Add(code);
                }
            }
        }

        return result;
    }

    private static int Table(byte[] font, ReadOnlySpan<byte> tag)
    {
        for (var i = 0; i < U16(font, 4); i++)
        {
            var record = 12 + (i * 16);
            if (font.AsSpan(record, 4).SequenceEqual(tag))
            {
                return U32(font, record + 8);
            }
        }

        return -1;
    }

    private static int U16(byte[] font, int at) => BinaryPrimitives.ReadUInt16BigEndian(font.AsSpan(at));

    private static int U32(byte[] font, int at) => BinaryPrimitives.ReadInt32BigEndian(font.AsSpan(at));
}
