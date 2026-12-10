using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace TheSingularityWorkshop.MicroBundleIngestor.Capabilities;

/// <summary>
/// Produces a stable JSON representation and byte-identity hash for a capability definition.
/// This is a capability-definition artifact, not a MicroBundle or a publication instruction.
/// </summary>
public static class CapabilityDefinitionSerializer
{
    public const string MediaType = "application/json";

    private static readonly JsonSerializerOptions SerializerOptions = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = false
    };

    public static CapabilityDefinitionArtifact CreateArtifact(CapabilityDefinition definition)
    {
        ArgumentNullException.ThrowIfNull(definition);

        var element = JsonSerializer.SerializeToElement(definition, SerializerOptions);
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream))
            WriteCanonical(element, writer);

        var bytes = stream.ToArray();
        var json = Encoding.UTF8.GetString(bytes);
        var hash = Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();

        return new CapabilityDefinitionArtifact(
            definition.CapabilityId,
            MediaType,
            "sha256:" + hash,
            json);
    }

    private static void WriteCanonical(JsonElement element, Utf8JsonWriter writer)
    {
        switch (element.ValueKind)
        {
            case JsonValueKind.Object:
                writer.WriteStartObject();
                foreach (var property in element.EnumerateObject()
                             .OrderBy(property => property.Name, StringComparer.Ordinal))
                {
                    writer.WritePropertyName(property.Name);
                    WriteCanonical(property.Value, writer);
                }
                writer.WriteEndObject();
                break;

            case JsonValueKind.Array:
                writer.WriteStartArray();
                foreach (var item in element.EnumerateArray())
                    WriteCanonical(item, writer);
                writer.WriteEndArray();
                break;

            case JsonValueKind.String:
                writer.WriteStringValue(element.GetString());
                break;

            case JsonValueKind.Number:
                element.WriteTo(writer);
                break;

            case JsonValueKind.True:
                writer.WriteBooleanValue(true);
                break;

            case JsonValueKind.False:
                writer.WriteBooleanValue(false);
                break;

            case JsonValueKind.Null:
            case JsonValueKind.Undefined:
                writer.WriteNullValue();
                break;

            default:
                throw new InvalidOperationException(
                    $"Unsupported JSON value kind '{element.ValueKind}'.");
        }
    }
}

/// <summary>
/// Canonical capability-definition JSON and its SHA-256 byte-identity hash.
/// The hash does not establish semantic identity, authorization, or MicroBundle publication.
/// </summary>
public sealed record CapabilityDefinitionArtifact(
    string CapabilityId,
    string MediaType,
    string ContentHash,
    string Json);
