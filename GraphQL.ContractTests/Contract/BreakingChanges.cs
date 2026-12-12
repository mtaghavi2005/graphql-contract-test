using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace GraphQL.ContractTests.Contract;

public sealed class BreakingChange
{
    public string Type { get; set; } = "";
    public string Path { get; set; } = "";
    public string Message { get; set; } = "";
    public JsonElement Meta { get; set; }

    public string Fingerprint => BreakingFingerprint.Calculate(Type, Path, Meta);
}

public static class BreakingFingerprint
{
    // Fingerprint v1 excludes the human-readable message and criticality reason.
    // 'meta' is Inspector's typed change metadata, with keys sorted recursively.
    public static string Calculate(string type, string path, JsonElement meta)
    {
        var canonical = "graphql-breaking-v1\n" + type + "\n" + path + "\n" +
                        CanonicalMeta(meta);
        return "sha256:" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(canonical)))
            .ToLowerInvariant();
    }

    public static string CanonicalMeta(JsonElement meta)
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream))
            WriteSorted(writer, meta);
        return Encoding.UTF8.GetString(stream.ToArray());
    }

    private static void WriteSorted(Utf8JsonWriter writer, JsonElement value)
    {
        switch (value.ValueKind)
        {
            case JsonValueKind.Object:
                writer.WriteStartObject();
                foreach (var property in value.EnumerateObject().OrderBy(x => x.Name, StringComparer.Ordinal))
                {
                    writer.WritePropertyName(property.Name);
                    WriteSorted(writer, property.Value);
                }
                writer.WriteEndObject();
                break;
            case JsonValueKind.Array:
                writer.WriteStartArray();
                foreach (var element in value.EnumerateArray())
                    WriteSorted(writer, element);
                writer.WriteEndArray();
                break;
            case JsonValueKind.Undefined:
            case JsonValueKind.Null:
                writer.WriteNullValue();
                break;
            default:
                value.WriteTo(writer);
                break;
        }
    }
}

public static class ContractJson
{
    public static readonly UTF8Encoding Utf8NoBom = new(encoderShouldEmitUTF8Identifier: false);

    public static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
    };
}
