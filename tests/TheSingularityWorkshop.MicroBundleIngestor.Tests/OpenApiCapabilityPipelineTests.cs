using System.Net;
using System.Text;
using TheSingularityWorkshop.MicroBundleIngestor.Api;
using TheSingularityWorkshop.MicroBundleIngestor.Capabilities;
using Xunit;

namespace TheSingularityWorkshop.MicroBundleIngestor.Tests;

public sealed class OpenApiCapabilityPipelineTests
{
    [Fact]
    public async Task IngestAndCompile_ProducesCapabilityWithInputAndOutputPorts()
    {
        const string json = """
        {
          "openapi": "3.0.3",
          "info": {
            "title": "Places API",
            "version": "1.2.0",
            "description": "Returns real-world places."
          },
          "servers": [
            { "url": "https://example.test/api", "description": "Test server" }
          ],
          "paths": {
            "/places": {
              "get": {
                "operationId": "findPlaces",
                "summary": "Find places",
                "parameters": [
                  {
                    "name": "latitude",
                    "in": "query",
                    "required": true,
                    "schema": { "type": "number" }
                  },
                  {
                    "name": "category",
                    "in": "query",
                    "required": false,
                    "schema": {
                      "type": "string",
                      "enum": [ "restaurant", "museum" ]
                    }
                  }
                ],
                "responses": {
                  "200": {
                    "description": "Places found",
                    "content": {
                      "application/json": { "schema": { "type": "array" } }
                    }
                  }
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
        var capability = CapabilityCompiler.Compile(apiDefinition);

        Assert.Equal("Places API", capability.Name);
        Assert.Equal("Places API:1.2.0", capability.CapabilityId);
        Assert.Equal(CapabilityKind.RemoteApi, capability.Kind);
        Assert.Equal("https://example.test/openapi.json", capability.Source);

        var operation = Assert.Single(capability.Operations);
        Assert.Equal("findPlaces", operation.OperationId);
        Assert.Equal("GET", operation.Method);
        Assert.Equal("/places", operation.Path);

        Assert.Collection(
            operation.Inputs,
            latitude =>
            {
                Assert.Equal("latitude", latitude.Name);
                Assert.Equal(CapabilityPortDirection.Input, latitude.Direction);
                Assert.Equal("number", latitude.ValueType);
                Assert.True(latitude.Required);
                Assert.Equal("geographic-coordinate", latitude.SemanticType);
            },
            category =>
            {
                Assert.Equal("category", category.Name);
                Assert.Equal(CapabilityPortDirection.Input, category.Direction);
                Assert.Equal("string", category.ValueType);
                Assert.False(category.Required);
                Assert.Equal("enumeration", category.SemanticType);
                Assert.Equal(["restaurant", "museum"], category.AllowedValues);
            });

        var output = Assert.Single(operation.Outputs);
        Assert.Equal("response-200", output.Name);
        Assert.Equal(CapabilityPortDirection.Output, output.Direction);
        Assert.Equal("array", output.ValueType);
        Assert.Equal("json", output.SemanticType);
        Assert.False(output.Required);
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
