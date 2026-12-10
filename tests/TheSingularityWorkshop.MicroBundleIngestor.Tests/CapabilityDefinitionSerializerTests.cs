using System.Security.Cryptography;
using System.Text;
using TheSingularityWorkshop.MicroBundleIngestor.Api;
using TheSingularityWorkshop.MicroBundleIngestor.Capabilities;
using Xunit;

namespace TheSingularityWorkshop.MicroBundleIngestor.Tests;

public sealed class CapabilityDefinitionSerializerTests
{
    [Fact]
    public void CreateArtifact_CanonicalizesObjectKeysAndHashesExactUtf8Bytes()
    {
        var first = Definition(new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal)
        {
            ["zeta"] = ["write"],
            ["alpha"] = ["read"]
        });
        var reordered = Definition(new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal)
        {
            ["alpha"] = ["read"],
            ["zeta"] = ["write"]
        });

        var firstArtifact = CapabilityDefinitionSerializer.CreateArtifact(first);
        var reorderedArtifact = CapabilityDefinitionSerializer.CreateArtifact(reordered);

        Assert.Equal(firstArtifact.Json, reorderedArtifact.Json);
        Assert.Equal(firstArtifact.ContentHash, reorderedArtifact.ContentHash);
        Assert.Equal(first.CapabilityId, firstArtifact.CapabilityId);
        Assert.Equal("application/json", firstArtifact.MediaType);

        var expectedHash = Convert.ToHexString(
            SHA256.HashData(Encoding.UTF8.GetBytes(firstArtifact.Json))).ToLowerInvariant();
        Assert.Equal("sha256:" + expectedHash, firstArtifact.ContentHash);
    }

    [Fact]
    public void CreateArtifact_ChangesHashWhenCapabilityContentChanges()
    {
        var original = CapabilityDefinitionSerializer.CreateArtifact(Definition(
            new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal)
            {
                ["places.read"] = ["read"]
            }));
        var changed = CapabilityDefinitionSerializer.CreateArtifact(Definition(
            new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal)
            {
                ["places.read"] = ["read", "write"]
            }));

        Assert.NotEqual(original.ContentHash, changed.ContentHash);
    }

    private static CapabilityDefinition Definition(
        IReadOnlyDictionary<string, IReadOnlyList<string>> schemes) =>
        new(
            "places:1.0",
            "Places",
            CapabilityKind.RemoteApi,
            "https://example.test/openapi.json",
            "1.0",
            [],
            [],
            SecurityRequirements:
            [
                new ApiSecurityRequirementDefinition(schemes)
            ]);
}
