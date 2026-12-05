using System.Net;
using System.Text;
using TheSingularityWorkshop.MicroBundleIngestor.Api;
using Xunit;

namespace TheSingularityWorkshop.MicroBundleIngestor.Tests;

public sealed class OpenApiPathParameterTests
{
    [Fact]
    public async Task IngestAsync_InheritsPathParametersAndAllowsOperationOverride()
    {
        const string json = """
        {
          "openapi": "3.0.3",
          "info": { "title": "Parameter API", "version": "1.0" },
          "paths": {
            "/tenants/{tenantId}/records": {
              "parameters": [
                {
                  "name": "tenantId",
                  "in": "path",
                  "required": true,
                  "schema": { "type": "string" }
                },
                {
                  "name": "limit",
                  "in": "query",
                  "required": false,
                  "description": "Path default",
                  "schema": { "type": "integer" }
                }
              ],
              "get": {
                "operationId": "listRecords",
                "parameters": [
                  {
                    "name": "limit",
                    "in": "query",
                    "required": true,
                    "description": "Operation override",
                    "schema": { "type": "integer", "minimum": 1 }
                  }
                ],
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
        Assert.Collection(
            operation.Parameters,
            tenantId =>
            {
                Assert.Equal("tenantId", tenantId.Name);
                Assert.Equal("path", tenantId.Location);
                Assert.True(tenantId.Required);
                Assert.Equal("string", tenantId.SchemaType);
            },
            limit =>
            {
                Assert.Equal("limit", limit.Name);
                Assert.Equal("query", limit.Location);
                Assert.True(limit.Required);
                Assert.Equal("Operation override", limit.Description);
                Assert.Equal("integer", limit.SchemaType);
            });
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
