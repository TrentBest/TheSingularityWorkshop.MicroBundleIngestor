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

    [Fact]
    public async Task IngestAndCompile_PreservesCompositionAndNonStringEnumValues()
    {
        const string json = """
        {
          "openapi": "3.1.0",
          "info": { "title": "Schema Composition API" },
          "paths": {
            "/records": {
              "post": {
                "requestBody": {
                  "content": {
                    "application/json": {
                      "schema": {
                        "allOf": [
                          { "type": "object", "required": [ "id" ] },
                          { "type": "object", "properties": { "id": { "type": "integer" } } }
                        ],
                        "oneOf": [
                          { "type": "string", "enum": [ "draft", "published" ] },
                          { "type": "integer", "enum": [ 1, 2 ] }
                        ],
                        "anyOf": [
                          { "type": "boolean" },
                          { "type": "null" }
                        ],
                        "not": { "type": "string", "enum": [ "forbidden" ] },
                        "enum": [ "open", 7, true, null ]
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
        Assert.Equal(new[] { "open" }, schema.AllowedValues);
        Assert.Equal(new[] { "\"open\"", "7", "true", "null" },
            schema.EnumValues!.Select(value => value.GetRawText()));
        Assert.Equal(2, schema.AllOf!.Count);
        Assert.Equal("id", Assert.Single(schema.AllOf[0].RequiredProperties));
        Assert.Equal("integer", Assert.Single(schema.AllOf[1].Properties).Schema.Type);
        Assert.Equal(2, schema.OneOf!.Count);
        Assert.Equal(["draft", "published"], schema.OneOf[0].AllowedValues);
        Assert.Equal(2, schema.AnyOf!.Count);
        Assert.Equal("boolean", schema.AnyOf[0].Type);
        Assert.Equal("string", schema.Not!.Type);

        var compiled = CapabilityCompiler.Compile(api);
        var compiledSchema = Assert.Single(compiled.Operations).Inputs.Single(port => port.Name == "body").Schema!;
        Assert.Equal(2, compiledSchema.AllOf!.Count);
        Assert.Equal(new[] { "\"open\"", "7", "true", "null" },
            compiledSchema.EnumValues!.Select(value => value.GetRawText()));
        Assert.Equal("string", compiledSchema.Not!.Type);
    }

    [Fact]
    public async Task IngestAndCompile_PreservesAdditionalPropertiesAndDiscriminatorMetadata()
    {
        const string json = """
        {
          "openapi": "3.1.0",
          "info": { "title": "Extensible Events API" },
          "paths": {
            "/events": {
              "post": {
                "requestBody": {
                  "content": {
                    "application/json": {
                      "schema": {
                        "type": "object",
                        "additionalProperties": {
                          "type": "string",
                          "maxLength": 128
                        },
                        "discriminator": {
                          "propertyName": "eventType",
                          "mapping": {
                            "created": "#/components/schemas/CreatedEvent",
                            "deleted": "https://schemas.example.test/DeletedEvent"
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
        Assert.Null(schema.AdditionalPropertiesAllowed);
        Assert.NotNull(schema.AdditionalPropertiesSchema);
        Assert.Equal("string", schema.AdditionalPropertiesSchema.Type);
        Assert.Equal(128, schema.AdditionalPropertiesSchema.MaxLength);
        Assert.Equal("eventType", schema.Discriminator!.PropertyName);
        Assert.Equal("#/components/schemas/CreatedEvent", schema.Discriminator.Mapping["created"]);
        Assert.Equal("https://schemas.example.test/DeletedEvent", schema.Discriminator.Mapping["deleted"]);

        var capability = CapabilityCompiler.Compile(api);
        var compiledSchema = Assert.Single(capability.Operations).Inputs.Single(port => port.Name == "body").Schema!;
        Assert.Equal("string", compiledSchema.AdditionalPropertiesSchema!.Type);
        Assert.Equal("eventType", compiledSchema.Discriminator!.PropertyName);
        Assert.Equal(2, compiledSchema.Discriminator.Mapping.Count);
    }

    [Fact]
    public async Task IngestAndCompile_PreservesOpenApi31TypeUnionsAndExclusiveBounds()
    {
        const string json = """
        {
          "openapi": "3.1.0",
          "info": { "title": "JSON Schema 2020-12 API" },
          "paths": {
            "/values": {
              "post": {
                "requestBody": {
                  "content": {
                    "application/json": {
                      "schema": {
                        "type": [ "string", "null" ],
                        "exclusiveMinimum": 2.5,
                        "exclusiveMaximum": 99.5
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
        Assert.Equal("string", schema.Type);
        Assert.Equal(new[] { "string", "null" }, schema.Types);
        Assert.True(schema.Nullable);
        Assert.Equal(2.5m, schema.ExclusiveMinimum);
        Assert.Equal(99.5m, schema.ExclusiveMaximum);

        var compiled = CapabilityCompiler.Compile(api);
        var compiledSchema = Assert.Single(compiled.Operations).Inputs.Single(port => port.Name == "body").Schema!;
        Assert.Equal(new[] { "string", "null" }, compiledSchema.Types);
        Assert.True(compiledSchema.Nullable);
        Assert.Equal(2.5m, compiledSchema.ExclusiveMinimum);
        Assert.Equal(99.5m, compiledSchema.ExclusiveMaximum);
    }

    [Fact]
    public async Task IngestAndCompile_ResolvesChainedLocalSchemaReferences()
    {
        const string json = """
        {
          "openapi": "3.1.0",
          "info": { "title": "Chained References API" },
          "paths": {
            "/records": {
              "post": {
                "requestBody": {
                  "content": {
                    "application/json": {
                      "schema": { "$ref": "#/components/schemas/RequestAlias" }
                    }
                  }
                },
                "responses": { "204": { "description": "No content" } }
              }
            }
          },
          "components": {
            "schemas": {
              "RequestAlias": { "$ref": "#/components/schemas/RequestPayload" },
              "RequestPayload": {
                "type": "object",
                "properties": { "name": { "type": "string" } }
              }
            }
          }
        }
        """;

        using var client = new HttpClient(new StubHandler(json));
        var api = await new OpenApiUrlIngestor(client)
            .IngestAsync(new Uri("https://example.test/openapi.json"));

        var schema = Assert.Single(api.Operations).RequestBody!.Schema!;
        Assert.Equal("object", schema.Type);
        Assert.Equal("string", Assert.Single(schema.Properties).Schema.Type);

        var compiled = CapabilityCompiler.Compile(api);
        var compiledSchema = Assert.Single(compiled.Operations).Inputs.Single(port => port.Name == "body").Schema!;
        Assert.Equal("string", Assert.Single(compiledSchema.Properties).Schema.Type);
    }

    [Fact]
    public async Task IngestAndCompile_RejectsCyclicLocalReferenceAliases()
    {
        const string json = """
        {
          "openapi": "3.1.0",
          "info": { "title": "Cyclic References API" },
          "paths": {
            "/records": {
              "post": {
                "requestBody": {
                  "content": {
                    "application/json": {
                      "schema": { "$ref": "#/components/schemas/AliasA" }
                    }
                  }
                },
                "responses": { "204": { "description": "No content" } }
              }
            }
          },
          "components": {
            "schemas": {
              "AliasA": { "$ref": "#/components/schemas/AliasB" },
              "AliasB": { "$ref": "#/components/schemas/AliasA" }
            }
          }
        }
        """;

        using var client = new HttpClient(new StubHandler(json));
        var api = await new OpenApiUrlIngestor(client)
            .IngestAsync(new Uri("https://example.test/openapi.json"));

        Assert.Null(Assert.Single(api.Operations).RequestBody!.Schema);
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
