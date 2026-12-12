using System.Net;
using System.Text;
using System.Text.Json;
using TheSingularityWorkshop.MicroBundleIngestor.Api;
using Xunit;

namespace TheSingularityWorkshop.MicroBundleIngestor.Tests;

public sealed class OpenApiExclusiveBoundDialectTests
{
    [Fact]
    public async Task OpenApi30_NormalizesBooleanExclusiveBoundsAgainstInclusiveValues()
    {
        const string json = """
        {
          "openapi": "3.0.3",
          "info": { "title": "Legacy bounds", "version": "1.0" },
          "paths": {
            "/measurements": {
              "post": {
                "requestBody": {
                  "content": {
                    "application/json": {
                      "schema": {
                        "type": "number",
                        "minimum": 10,
                        "exclusiveMinimum": true,
                        "maximum": 20,
                        "exclusiveMaximum": true
                      }
                    }
                  }
                },
                "responses": { "204": { "description": "Accepted" } }
              }
            }
          }
        }
        """;

        using var client = new HttpClient(new StubHandler(json));
        var api = await new OpenApiUrlIngestor(client)
            .IngestAsync(new Uri("https://example.test/openapi.json"));
        var schema = Assert.Single(api.Operations).RequestBody!.Schema!;

        Assert.Equal(10m, schema.ExclusiveMinimum);
        Assert.Equal(20m, schema.ExclusiveMaximum);

        using var lowerBoundary = JsonDocument.Parse("10");
        var lowerIssues = ApiSchemaValidator.Validate(lowerBoundary.RootElement, schema);
        Assert.Contains(lowerIssues, issue => issue.Code == "exclusiveMinimum" && issue.IsError);

        using var upperBoundary = JsonDocument.Parse("20");
        var upperIssues = ApiSchemaValidator.Validate(upperBoundary.RootElement, schema);
        Assert.Contains(upperIssues, issue => issue.Code == "exclusiveMaximum" && issue.IsError);

        using var interior = JsonDocument.Parse("15");
        Assert.Empty(ApiSchemaValidator.Validate(interior.RootElement, schema));
    }

    [Fact]
    public async Task OpenApi31_RetainsNumericExclusiveBounds()
    {
        const string json = """
        {
          "openapi": "3.1.0",
          "info": { "title": "Modern bounds", "version": "1.0" },
          "paths": {
            "/measurements": {
              "post": {
                "requestBody": {
                  "content": {
                    "application/json": {
                      "schema": {
                        "type": "number",
                        "exclusiveMinimum": 10,
                        "exclusiveMaximum": 20
                      }
                    }
                  }
                },
                "responses": { "204": { "description": "Accepted" } }
              }
            }
          }
        }
        """;

        using var client = new HttpClient(new StubHandler(json));
        var api = await new OpenApiUrlIngestor(client)
            .IngestAsync(new Uri("https://example.test/openapi.json"));
        var schema = Assert.Single(api.Operations).RequestBody!.Schema!;

        Assert.Equal(10m, schema.ExclusiveMinimum);
        Assert.Equal(20m, schema.ExclusiveMaximum);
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
