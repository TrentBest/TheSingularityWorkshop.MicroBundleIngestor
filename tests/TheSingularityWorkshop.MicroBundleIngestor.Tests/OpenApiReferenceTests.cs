using System.Net;
using System.Text;
using TheSingularityWorkshop.MicroBundleIngestor.Api;
using TheSingularityWorkshop.MicroBundleIngestor.Capabilities;
using Xunit;

namespace TheSingularityWorkshop.MicroBundleIngestor.Tests;

public sealed class OpenApiReferenceTests
{
    [Fact]
    public async Task IngestAndCompile_ResolvesLocalParameterRequestBodyAndResponseReferences()
    {
        const string json = """
        {
          "openapi": "3.0.3",
          "info": { "title": "Referenced API", "version": "1.0" },
          "paths": {
            "/places": {
              "parameters": [
                { "$ref": "#/components/parameters/TenantId" }
              ],
              "post": {
                "operationId": "createPlace",
                "requestBody": { "$ref": "#/components/requestBodies/CreatePlace" },
                "responses": {
                  "201": { "$ref": "#/components/responses/CreatedPlace" }
                }
              }
            }
          },
          "components": {
            "parameters": {
              "TenantId": {
                "name": "tenantId",
                "in": "path",
                "required": true,
                "schema": { "type": "string" }
              }
            },
            "requestBodies": {
              "CreatePlace": {
                "required": true,
                "description": "Place payload",
                "content": {
                  "application/json": {
                    "schema": { "$ref": "#/components/schemas/Place" }
                  }
                }
              }
            },
            "responses": {
              "CreatedPlace": {
                "description": "Created",
                "content": {
                  "application/json": {
                    "schema": { "$ref": "#/components/schemas/Place" }
                  }
                }
              }
            },
            "schemas": {
              "Place": { "type": "object" }
            }
          }
        }
        """;

        using var client = new HttpClient(new StubHandler(json));
        var ingestor = new OpenApiUrlIngestor(client);

        var api = await ingestor.IngestAsync(new Uri("https://example.test/openapi.json"));
        var apiOperation = Assert.Single(api.Operations);
        var parameter = Assert.Single(apiOperation.Parameters);

        Assert.Equal("tenantId", parameter.Name);
        Assert.Equal("path", parameter.Location);
        Assert.True(parameter.Required);
        Assert.Equal("string", parameter.SchemaType);

        Assert.NotNull(apiOperation.RequestBody);
        Assert.True(apiOperation.RequestBody.Required);
        Assert.Equal("application/json", apiOperation.RequestBody.ContentType);
        Assert.Equal("object", apiOperation.RequestBody.SchemaType);

        var response = Assert.Single(apiOperation.Responses);
        Assert.Equal("201", response.StatusCode);
        Assert.Equal("Created", response.Description);
        Assert.Equal("application/json", response.ContentType);
        Assert.Equal("object", response.SchemaType);

        var capability = CapabilityCompiler.Compile(api);
        var operation = Assert.Single(capability.Operations);
        Assert.Equal(["tenantId", "body"], operation.Inputs.Select(port => port.Name));
        Assert.Equal("object", operation.Inputs[1].ValueType);
        Assert.Equal("object", Assert.Single(operation.Outputs).ValueType);
    }

    [Fact]
    public async Task IngestAsync_DoesNotResolveExternalReferences()
    {
        const string json = """
        {
          "openapi": "3.0.3",
          "info": { "title": "External Reference API" },
          "paths": {
            "/places": {
              "get": {
                "parameters": [
                  { "$ref": "https://example.test/common.yaml#/parameters/Limit" }
                ],
                "responses": { "200": { "description": "OK" } }
              }
            }
          }
        }
        """;

        using var client = new HttpClient(new StubHandler(json));
        var ingestor = new OpenApiUrlIngestor(client);

        var api = await ingestor.IngestAsync(new Uri("https://example.test/openapi.json"));

        Assert.Empty(Assert.Single(api.Operations).Parameters);
    }

    [Fact]
    public async Task OpenApi31_SchemaReferenceSiblingsAreAppliedAlongsideReferencedSchema()
    {
        const string json = """
        {
          "openapi": "3.1.0",
          "info": { "title": "Reference Siblings API" },
          "paths": {
            "/records": {
              "post": {
                "requestBody": {
                  "content": {
                    "application/json": {
                      "schema": {
                        "$ref": "#/components/schemas/RecordName",
                        "maxLength": 12,
                        "pattern": "^[a-z]+$"
                      }
                    }
                  }
                },
                "responses": { "204": { "description": "No content" } }
              }
            }
          },
          "components": {
            "schemas": {
              "RecordName": { "type": "string", "minLength": 3 }
            }
          }
        }
        """;

        using var client = new HttpClient(new StubHandler(json));
        var api = await new OpenApiUrlIngestor(client)
            .IngestAsync(new Uri("https://example.test/openapi.json"));

        var schema = Assert.Single(api.Operations).RequestBody!.Schema!;
        Assert.Equal("string", schema.Type);
        Assert.NotNull(schema.AllOf);
        Assert.Equal(1, schema.AllOf.Count);
        Assert.Equal(3, schema.MinLength);
        Assert.Equal(12, schema.AllOf[0].MaxLength);
        Assert.Equal("^[a-z]+$", schema.AllOf[0].Pattern);

        var compiled = CapabilityCompiler.Compile(api);
        var compiledSchema = Assert.Single(compiled.Operations).Inputs.Single(port => port.Name == "body").Schema!;
        Assert.Equal(3, compiledSchema.MinLength);
        Assert.Equal(12, Assert.Single(compiledSchema.AllOf!).MaxLength);
    }

    [Fact]
    public async Task OpenApi30_SchemaReferenceSiblingsRemainIgnoredByReferenceSemantics()
    {
        const string json = """
        {
          "openapi": "3.0.3",
          "info": { "title": "Legacy Reference API" },
          "paths": {
            "/records": {
              "post": {
                "requestBody": {
                  "content": {
                    "application/json": {
                      "schema": {
                        "$ref": "#/components/schemas/RecordName",
                        "maxLength": 12
                      }
                    }
                  }
                },
                "responses": { "204": { "description": "No content" } }
              }
            }
          },
          "components": {
            "schemas": {
              "RecordName": { "type": "string", "minLength": 3 }
            }
          }
        }
        """;

        using var client = new HttpClient(new StubHandler(json));
        var api = await new OpenApiUrlIngestor(client)
            .IngestAsync(new Uri("https://example.test/openapi.json"));

        var schema = Assert.Single(api.Operations).RequestBody!.Schema!;
        Assert.Equal(3, schema.MinLength);
        Assert.Null(schema.AllOf);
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
