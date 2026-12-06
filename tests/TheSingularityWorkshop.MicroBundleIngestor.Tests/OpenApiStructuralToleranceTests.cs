using System.Net;
using System.Text;
using TheSingularityWorkshop.MicroBundleIngestor.Api;
using Xunit;

namespace TheSingularityWorkshop.MicroBundleIngestor.Tests;

public sealed class OpenApiStructuralToleranceTests
{
    [Fact]
    public async Task IngestAsync_RejectsNonObjectDocumentRootWithDomainError()
    {
        using var client = new HttpClient(new StubHandler("[]"));
        var ingestor = new OpenApiUrlIngestor(client);

        var exception = await Assert.ThrowsAsync<InvalidDataException>(() =>
            ingestor.IngestAsync(new Uri("https://example.test/openapi.json")));

        Assert.Contains("JSON object", exception.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task IngestAsync_SkipsNonObjectPathItems()
    {
        const string json = """
        {
          "openapi": "3.0.3",
          "info": { "title": "Tolerant API" },
          "paths": {
            "/malformed": "not-a-path-item",
            "/valid": {
              "get": {
                "responses": { "200": { "description": "OK" } }
              }
            }
          }
        }
        """;

        using var client = new HttpClient(new StubHandler(json));
        var ingestor = new OpenApiUrlIngestor(client);

        var definition = await ingestor.IngestAsync(new Uri("https://example.test/openapi.json"));

        var operation = Assert.Single(definition.Operations);
        Assert.Equal("/valid", operation.Path);
    }

    [Fact]
    public async Task IngestAsync_PreservesMediaTypesWhenMediaEntriesAreMalformed()
    {
        const string json = """
        {
          "openapi": "3.0.3",
          "info": { "title": "Tolerant API" },
          "paths": {
            "/items": {
              "post": {
                "requestBody": {
                  "content": { "application/json": "malformed-media-entry" }
                },
                "responses": {
                  "200": {
                    "description": "OK",
                    "content": { "application/json": "malformed-media-entry" }
                  }
                }
              }
            }
          }
        }
        """;

        using var client = new HttpClient(new StubHandler(json));
        var ingestor = new OpenApiUrlIngestor(client);

        var operation = Assert.Single((await ingestor.IngestAsync(
            new Uri("https://example.test/openapi.json"))).Operations);

        Assert.Equal("application/json", operation.RequestBody?.ContentType);
        Assert.Null(operation.RequestBody?.SchemaType);
        var response = Assert.Single(operation.Responses);
        Assert.Equal("application/json", response.ContentType);
        Assert.Null(response.SchemaType);
    }

    private sealed class StubHandler(string body) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(body, Encoding.UTF8, "application/json")
            });
    }
}
