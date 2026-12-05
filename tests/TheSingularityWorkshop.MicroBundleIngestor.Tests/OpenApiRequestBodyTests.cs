using System.Net;
using System.Text;
using TheSingularityWorkshop.MicroBundleIngestor.Api;
using TheSingularityWorkshop.MicroBundleIngestor.Capabilities;
using Xunit;

namespace TheSingularityWorkshop.MicroBundleIngestor.Tests;

public sealed class OpenApiRequestBodyTests
{
    [Fact]
    public async Task IngestAndCompile_MapsInlineRequestBodyToRequiredInputPort()
    {
        const string json = """
        {
          "openapi": "3.0.3",
          "info": { "title": "Places API", "version": "1.0" },
          "paths": {
            "/places": {
              "post": {
                "operationId": "createPlace",
                "requestBody": {
                  "required": true,
                  "description": "The place to create.",
                  "content": {
                    "application/json": {
                      "schema": { "type": "object" }
                    }
                  }
                },
                "responses": {
                  "201": { "description": "Created" }
                }
              }
            }
          }
        }
        """;

        using var client = new HttpClient(new StubHandler(json));
        var ingestor = new OpenApiUrlIngestor(client);

        var apiDefinition = await ingestor.IngestAsync(
            new Uri("https://example.test/openapi.json"));
        var apiOperation = Assert.Single(apiDefinition.Operations);

        Assert.NotNull(apiOperation.RequestBody);
        Assert.True(apiOperation.RequestBody.Required);
        Assert.Equal("The place to create.", apiOperation.RequestBody.Description);
        Assert.Equal("application/json", apiOperation.RequestBody.ContentType);
        Assert.Equal("object", apiOperation.RequestBody.SchemaType);

        var capability = CapabilityCompiler.Compile(apiDefinition);
        var operation = Assert.Single(capability.Operations);
        var body = Assert.Single(operation.Inputs);

        Assert.Equal("body", body.Name);
        Assert.Equal(CapabilityPortDirection.Input, body.Direction);
        Assert.Equal("object", body.ValueType);
        Assert.True(body.Required);
        Assert.Equal("json", body.SemanticType);
    }

    [Fact]
    public async Task IngestAsync_LeavesAbsentRequestBodyNull()
    {
        const string json = """
        {
          "openapi": "3.0.3",
          "info": { "title": "Places API" },
          "paths": {
            "/places": {
              "get": {
                "responses": { "200": { "description": "OK" } }
              }
            }
          }
        }
        """;

        using var client = new HttpClient(new StubHandler(json));
        var ingestor = new OpenApiUrlIngestor(client);

        var definition = await ingestor.IngestAsync(
            new Uri("https://example.test/openapi.json"));

        Assert.Null(Assert.Single(definition.Operations).RequestBody);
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
