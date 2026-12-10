using System.Net;
using System.Text;
using TheSingularityWorkshop.MicroBundleIngestor.Api;
using TheSingularityWorkshop.MicroBundleIngestor.Capabilities;
using Xunit;

namespace TheSingularityWorkshop.MicroBundleIngestor.Tests;

public sealed class OpenApiSecurityTests
{
    [Fact]
    public async Task IngestAndCompile_PreservesOpenApiSecuritySchemesAndEffectiveRequirements()
    {
        const string json = """
        {
          "openapi": "3.1.0",
          "info": { "title": "Protected Places API", "version": "2.0" },
          "components": {
            "securitySchemes": {
              "bearerAuth": {
                "type": "http",
                "scheme": "bearer",
                "bearerFormat": "JWT",
                "description": "Access token supplied by the trusted host."
              },
              "apiKey": {
                "type": "apiKey",
                "name": "X-Workshop-Key",
                "in": "header"
              },
              "workshopOAuth": {
                "type": "oauth2",
                "flows": {
                  "clientCredentials": {
                    "tokenUrl": "https://identity.example.test/token",
                    "scopes": {
                      "places.read": "Read places",
                      "places.write": "Create places"
                    }
                  }
                }
              }
            }
          },
          "security": [
            { "bearerAuth": [] },
            { "workshopOAuth": [ "places.read" ], "apiKey": [] }
          ],
          "paths": {
            "/places": {
              "get": {
                "operationId": "listPlaces",
                "responses": { "200": { "description": "OK" } }
              },
              "post": {
                "operationId": "createPlace",
                "security": [
                  { "workshopOAuth": [ "places.write" ] }
                ],
                "responses": { "201": { "description": "Created" } }
              },
              "delete": {
                "operationId": "deletePlaces",
                "security": [],
                "responses": { "204": { "description": "Deleted" } }
              }
            }
          }
        }
        """;

        using var client = new HttpClient(new StubHandler(json));
        var api = await new OpenApiUrlIngestor(client)
            .IngestAsync(new Uri("https://example.test/openapi.json"));

        Assert.Equal(3, api.SecuritySchemes!.Count);
        var bearer = Assert.Single(api.SecuritySchemes, scheme => scheme.Name == "bearerAuth");
        Assert.Equal("http", bearer.Type);
        Assert.Equal("bearer", bearer.Scheme);
        Assert.Equal("JWT", bearer.BearerFormat);

        var apiKey = Assert.Single(api.SecuritySchemes, scheme => scheme.Name == "apiKey");
        Assert.Equal("X-Workshop-Key", apiKey.ParameterName);
        Assert.Equal("header", apiKey.In);

        var oauth = Assert.Single(api.SecuritySchemes, scheme => scheme.Name == "workshopOAuth");
        var flow = Assert.Single(oauth.OAuthFlows);
        Assert.Equal("clientCredentials", flow.Key);
        Assert.Equal("https://identity.example.test/token", flow.Value.TokenUrl);
        Assert.Equal("Read places", flow.Value.Scopes["places.read"]);

        Assert.Equal(2, api.SecurityRequirements!.Count);
        Assert.Equal(2, api.SecurityRequirements[1].Schemes.Count);
        Assert.Empty(api.SecurityRequirements[0].Schemes["bearerAuth"]);

        var capability = CapabilityCompiler.Compile(api);
        Assert.Equal(3, capability.SecuritySchemes!.Count);

        var list = Assert.Single(capability.Operations, operation => operation.OperationId == "listPlaces");
        Assert.Equal(2, list.SecurityRequirements!.Count);

        var create = Assert.Single(capability.Operations, operation => operation.OperationId == "createPlace");
        var createRequirement = Assert.Single(create.SecurityRequirements!);
        Assert.Equal(new[] { "places.write" }, createRequirement.Schemes["workshopOAuth"]);

        var delete = Assert.Single(capability.Operations, operation => operation.OperationId == "deletePlaces");
        Assert.Empty(delete.SecurityRequirements!);
    }

    [Fact]
    public async Task IngestAsync_PreservesSwagger2SecurityDefinitionsAndRequirements()
    {
        const string json = """
        {
          "swagger": "2.0",
          "info": { "title": "Legacy API" },
          "securityDefinitions": {
            "basicAuth": { "type": "basic" },
            "key": { "type": "apiKey", "name": "X-Key", "in": "header" },
            "oauth": {
              "type": "oauth2",
              "flow": "accessCode",
              "authorizationUrl": "https://identity.example.test/authorize",
              "tokenUrl": "https://identity.example.test/token",
              "scopes": { "legacy.read": "Read legacy data" }
            }
          },
          "security": [ { "basicAuth": [] }, { "oauth": [ "legacy.read" ] } ],
          "paths": {
            "/legacy": {
              "get": {
                "responses": { "200": { "description": "OK" } }
              }
            }
          }
        }
        """;

        using var client = new HttpClient(new StubHandler(json));
        var api = await new OpenApiUrlIngestor(client)
            .IngestAsync(new Uri("https://example.test/swagger.json"));

        Assert.Equal(3, api.SecuritySchemes!.Count);
        Assert.Equal("basic", Assert.Single(api.SecuritySchemes, scheme => scheme.Name == "basicAuth").Scheme);
        var oauth = Assert.Single(api.SecuritySchemes, scheme => scheme.Name == "oauth");
        Assert.True(oauth.OAuthFlows.ContainsKey("authorizationCode"));
        Assert.Equal("https://identity.example.test/authorize",
            oauth.OAuthFlows["authorizationCode"].AuthorizationUrl);
        Assert.Equal(2, api.SecurityRequirements!.Count);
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
