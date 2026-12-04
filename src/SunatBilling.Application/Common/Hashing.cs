using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace SunatBilling.Application.Common;

public static class Hashing
{
    private static readonly JsonSerializerOptions Normalized = new(Json.Options) { Converters = { new ScaleFreeDecimal() } };

    public static byte[] OfRequest<T>(T request) => SHA256.HashData(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(request, Normalized)));

    // 0.5 and 0.50 are the same sale, so a retry must not look like different content
    private sealed class ScaleFreeDecimal : JsonConverter<decimal>
    {
        public override decimal Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) => reader.GetDecimal();

        public override void Write(Utf8JsonWriter writer, decimal value, JsonSerializerOptions options) =>
            writer.WriteNumberValue(value / 1.0000000000000000000000000000m);
    }
}
