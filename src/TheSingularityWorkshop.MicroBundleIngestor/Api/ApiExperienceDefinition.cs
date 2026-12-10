using System.Text.Json;
using System.Text.Json.Serialization;

namespace TheSingularityWorkshop.MicroBundleIngestor.Api;

public sealed record ApiExperienceDefinition(
    [property: JsonPropertyName("sourceUrl")] string SourceUrl,
    [property: JsonPropertyName("title")] string Title,
    [property: JsonPropertyName("description")] string? Description,
    [property: JsonPropertyName("apiVersion")] string? ApiVersion,
    [property: JsonPropertyName("servers")] IReadOnlyList<ApiServerDefinition> Servers,
    [property: JsonPropertyName("operations")] IReadOnlyList<ApiOperationDefinition> Operations,
    [property: JsonPropertyName("securitySchemes")] IReadOnlyList<ApiSecuritySchemeDefinition>? SecuritySchemes = null,
    [property: JsonPropertyName("securityRequirements")] IReadOnlyList<ApiSecurityRequirementDefinition>? SecurityRequirements = null);

public sealed record ApiServerDefinition(
    [property: JsonPropertyName("url")] string Url,
    [property: JsonPropertyName("description")] string? Description);

public sealed record ApiOperationDefinition(
    [property: JsonPropertyName("operationId")] string OperationId,
    [property: JsonPropertyName("method")] string Method,
    [property: JsonPropertyName("path")] string Path,
    [property: JsonPropertyName("summary")] string? Summary,
    [property: JsonPropertyName("description")] string? Description,
    [property: JsonPropertyName("parameters")] IReadOnlyList<ApiParameterDefinition> Parameters,
    [property: JsonPropertyName("responses")] IReadOnlyList<ApiResponseDefinition> Responses,
    [property: JsonPropertyName("requestBody")] ApiRequestBodyDefinition? RequestBody = null,
    [property: JsonPropertyName("securityRequirements")] IReadOnlyList<ApiSecurityRequirementDefinition>? SecurityRequirements = null);

public sealed record ApiParameterDefinition(
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("location")] string Location,
    [property: JsonPropertyName("required")] bool Required,
    [property: JsonPropertyName("schema")] string? SchemaType,
    [property: JsonPropertyName("description")] string? Description,
    [property: JsonPropertyName("enum")] IReadOnlyList<string> AllowedValues,
    [property: JsonPropertyName("schemaShape")] ApiSchemaDefinition? Schema = null);

public sealed record ApiRequestBodyDefinition(
    [property: JsonPropertyName("required")] bool Required,
    [property: JsonPropertyName("description")] string? Description,
    [property: JsonPropertyName("contentType")] string? ContentType,
    [property: JsonPropertyName("schema")] string? SchemaType,
    [property: JsonPropertyName("schemaShape")] ApiSchemaDefinition? Schema = null);

public sealed record ApiResponseDefinition(
    [property: JsonPropertyName("statusCode")] string StatusCode,
    [property: JsonPropertyName("description")] string? Description,
    [property: JsonPropertyName("schema")] string? SchemaType,
    [property: JsonPropertyName("contentType")] string? ContentType,
    [property: JsonPropertyName("schemaShape")] ApiSchemaDefinition? Schema = null);

public sealed record ApiSchemaDefinition(
    [property: JsonPropertyName("type")] string? Type,
    [property: JsonPropertyName("format")] string? Format,
    [property: JsonPropertyName("nullable")] bool Nullable,
    [property: JsonPropertyName("enum")] IReadOnlyList<string> AllowedValues,
    [property: JsonPropertyName("properties")] IReadOnlyList<ApiSchemaPropertyDefinition> Properties,
    [property: JsonPropertyName("items")] ApiSchemaDefinition? Items,
    [property: JsonPropertyName("minimum")] decimal? Minimum,
    [property: JsonPropertyName("maximum")] decimal? Maximum,
    [property: JsonPropertyName("minLength")] int? MinLength,
    [property: JsonPropertyName("maxLength")] int? MaxLength,
    [property: JsonPropertyName("minItems")] int? MinItems,
    [property: JsonPropertyName("maxItems")] int? MaxItems,
    [property: JsonPropertyName("required")] IReadOnlyList<string> RequiredProperties,
    [property: JsonPropertyName("pattern")] string? Pattern = null,
    [property: JsonPropertyName("minProperties")] int? MinProperties = null,
    [property: JsonPropertyName("maxProperties")] int? MaxProperties = null,
    [property: JsonPropertyName("enumValues")] IReadOnlyList<JsonElement>? EnumValues = null,
    [property: JsonPropertyName("allOf")] IReadOnlyList<ApiSchemaDefinition>? AllOf = null,
    [property: JsonPropertyName("oneOf")] IReadOnlyList<ApiSchemaDefinition>? OneOf = null,
    [property: JsonPropertyName("anyOf")] IReadOnlyList<ApiSchemaDefinition>? AnyOf = null,
    [property: JsonPropertyName("not")] ApiSchemaDefinition? Not = null,
    [property: JsonPropertyName("additionalPropertiesAllowed")] bool? AdditionalPropertiesAllowed = null,
    [property: JsonPropertyName("additionalPropertiesSchema")] ApiSchemaDefinition? AdditionalPropertiesSchema = null,
    [property: JsonPropertyName("discriminator")] ApiDiscriminatorDefinition? Discriminator = null,
    [property: JsonPropertyName("types")] IReadOnlyList<string>? Types = null,
    [property: JsonPropertyName("exclusiveMinimum")] decimal? ExclusiveMinimum = null,
    [property: JsonPropertyName("exclusiveMaximum")] decimal? ExclusiveMaximum = null);

public sealed record ApiDiscriminatorDefinition(
    [property: JsonPropertyName("propertyName")] string PropertyName,
    [property: JsonPropertyName("mapping")] IReadOnlyDictionary<string, string> Mapping);

public sealed record ApiSchemaPropertyDefinition(
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("schema")] ApiSchemaDefinition Schema);

public sealed record ApiSecuritySchemeDefinition(
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("type")] string Type,
    [property: JsonPropertyName("description")] string? Description,
    [property: JsonPropertyName("parameterName")] string? ParameterName,
    [property: JsonPropertyName("in")] string? In,
    [property: JsonPropertyName("scheme")] string? Scheme,
    [property: JsonPropertyName("bearerFormat")] string? BearerFormat,
    [property: JsonPropertyName("openIdConnectUrl")] string? OpenIdConnectUrl,
    [property: JsonPropertyName("oauthFlows")] IReadOnlyDictionary<string, ApiOAuthFlowDefinition> OAuthFlows);

public sealed record ApiOAuthFlowDefinition(
    [property: JsonPropertyName("authorizationUrl")] string? AuthorizationUrl,
    [property: JsonPropertyName("tokenUrl")] string? TokenUrl,
    [property: JsonPropertyName("refreshUrl")] string? RefreshUrl,
    [property: JsonPropertyName("scopes")] IReadOnlyDictionary<string, string> Scopes);

/// <summary>One OpenAPI security alternative; schemes within it are required together.</summary>
public sealed record ApiSecurityRequirementDefinition(
    [property: JsonPropertyName("schemes")] IReadOnlyDictionary<string, IReadOnlyList<string>> Schemes);
