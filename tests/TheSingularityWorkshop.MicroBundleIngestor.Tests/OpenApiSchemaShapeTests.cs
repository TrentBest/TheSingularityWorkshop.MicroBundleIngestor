using System.Net;
using System.Text;
using TheSingularityWorkshop.MicroBundleIngestor.Api;
using TheSingularityWorkshop.MicroBundleIngestor.Capabilities;
using Xunit;

namespace TheSingularityWorkshop.MicroBundleIngestor.Tests;

public sealed class OpenApiSchemaShapeTests
{
    [Fact]
    public async Task IngestAndCompile_PreservesBoundedNestedSchemaShape()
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
                  "content": {
                    "application/json": {
                      "schema": {
                        "type": "object",
                        "minProperties": 1,
                        "maxProperties": 8,
                        "required": [ "name", "coordinates" ],
                        "properties": {
                          "name": {
                            "type": "string",
                            "format": "slug",
                            "pattern": "^[a-z0-9-]+$",
                            "minLength": 2,
                            "maxLength": 64
                          },
                          "coordinates": {
                            "type": "array",
                            "minItems": 2,
                            "maxItems": 2,
                            "items": {
                              "type": "number",
                              "format": "double",
                              "minimum": -180,
                              "maximum": 180
                            }
                          }
                        }
                      }
                    }
                  }
                },
                "responses": {
                  "201": {
                    "description": "Created",
                    "content": {
                      "application/json": {
                        "schema": {
                          "type": "object",
                          "properties": {
                            "id": { "type": "string", "format": "uuid" }
                          }
                        }
                      }
                    }
                  }
                }
              }
            }
          }
        }
        """;

        using var client = new HttpClient(new StubHandler(json));
        var api = await new OpenApiUrlIngestor(client)
            .IngestAsync(new Uri("https://example.test/openapi.json"));

        var operation = Assert.Single(api.Operations);
        var body = Assert.IsType<ApiRequestBodyDefinition>(operation.RequestBody);
        Assert.NotNull(body.Schema);
        Assert.Equal("object", body.Schema.Type);
        Assert.Equal(["name", "coordinates"], body.Schema.RequiredProperties);
        Assert.Equal(1, body.Schema.MinProperties);
        Assert.Equal(8, body.Schema.MaxProperties);

        var name = Assert.Single(body.Schema.Properties, property => property.Name == "name");
        Assert.Equal("slug", name.Schema.Format);
        Assert.Equal("^[a-z0-9-]+$", name.Schema.Pattern);
        Assert.Equal(2, name.Schema.MinLength);
        Assert.Equal(64, name.Schema.MaxLength);

        var coordinates = Assert.Single(body.Schema.Properties, property => property.Name == "coordinates");
        Assert.Equal("array", coordinates.Schema.Type);
        Assert.Equal(2, coordinates.Schema.MinItems);
        Assert.Equal(2, coordinates.Schema.MaxItems);
        Assert.NotNull(coordinates.Schema.Items);
        Assert.Equal("double", coordinates.Schema.Items.Format);
        Assert.Equal(-180m, coordinates.Schema.Items.Minimum);
        Assert.Equal(180m, coordinates.Schema.Items.Maximum);

        var capability = CapabilityCompiler.Compile(api);
        var compiledBody = Assert.Single(capability.Operations).Inputs.Single(port => port.Name == "body");
        Assert.NotNull(compiledBody.Schema);
        Assert.Equal("object", compiledBody.Schema.Type);
        Assert.Equal(
            "^[a-z0-9-]+$",
            Assert.Single(compiledBody.Schema.Properties, property => property.Name == "name").Schema.Pattern);
        Assert.Equal(1, compiledBody.Schema.MinProperties);
        Assert.Equal(8, compiledBody.Schema.MaxProperties);
        Assert.Equal("uuid", Assert.Single(Assert.Single(capability.Operations).Outputs).Schema!.Properties.Single().Schema.Format);
    }

    [Fact]
    public async Task IngestAsync_StopsNestedSchemaExpansionAtConfiguredDepth()
    {
        const string json = """
        {
          "openapi": "3.0.3",
          "info": { "title": "Depth API" },
          "paths": {
            "/items": {
              "post": {
                "requestBody": {
                  "content": {
                    "application/json": {
                      "schema": {
                        "type": "object",
                        "properties": {
                          "level1": {
                            "type": "object",
                            "properties": {
                              "level2": {
                                "type": "object",
                                "properties": {
                                  "level3": { "type": "string" }
                                }
                              }
                            }
                          }
                        }
                      }
                    }
                  }
                },
                "responses": { "204": { "description": "No content" } }
              }
            }
          }
        }
        """;

        using var client = new HttpClient(new StubHandler(json));
        var api = await new OpenApiUrlIngestor(client)
            .IngestAsync(new Uri("https://example.test/openapi.json"));

        var schema = Assert.Single(api.Operations).RequestBody!.Schema!;
        Assert.NotNull(schema.Properties.Single().Schema.Properties.Single().Schema);
        Assert.Empty(schema.Properties.Single().Schema.Properties.Single().Schema.Properties.Single().Schema.Properties);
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
