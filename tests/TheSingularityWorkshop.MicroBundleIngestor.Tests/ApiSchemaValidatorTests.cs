using System.Text.Json;
using TheSingularityWorkshop.MicroBundleIngestor.Api;
using Xunit;

namespace TheSingularityWorkshop.MicroBundleIngestor.Tests;

public sealed class ApiSchemaValidatorTests
{
    [Fact]
    public void Validate_ReportsRequiredTypesLengthsAndDisallowedProperties()
    {
        var schema = Schema(
            "object",
            properties: [new ApiSchemaPropertyDefinition("name", Schema("string", minLength: 2))],
            required: ["name"],
            additionalPropertiesAllowed: false);

        using var document = JsonDocument.Parse("""{"name":"A","unexpected":true}""");
        var issues = ApiSchemaValidator.Validate(document.RootElement, schema);

        Assert.Contains(issues, issue => issue.Code == "minLength" && issue.Path == "$[\"name\"]" && issue.IsError);
        Assert.Contains(issues, issue => issue.Code == "additionalProperties" && issue.Path == "$[\"unexpected\"]" && issue.IsError);
    }

    [Fact]
    public void Validate_ReportsMissingRequiredPropertyAndHonorsNullable()
    {
        var schema = Schema("object", required: ["id"],
            properties: [new ApiSchemaPropertyDefinition("note", Schema("string", nullable: true))]);

        using var document = JsonDocument.Parse("""{"note":null}""");
        var issues = ApiSchemaValidator.Validate(document.RootElement, schema);

        var issue = Assert.Single(issues);
        Assert.Equal("required", issue.Code);
        Assert.Equal("$[\"id\"]", issue.Path);
        Assert.True(issue.IsError);
    }

    [Fact]
    public void Validate_EnforcesExclusiveNumericBoundsAndArrayItemSchemas()
    {
        var schema = Schema(
            "array",
            items: Schema("integer", exclusiveMinimum: 0, exclusiveMaximum: 5),
            minItems: 2,
            maxItems: 3);

        using var document = JsonDocument.Parse("[0,2,5]");
        var issues = ApiSchemaValidator.Validate(document.RootElement, schema);

        Assert.Contains(issues, issue => issue.Code == "exclusiveMinimum" && issue.Path == "$[0]");
        Assert.Contains(issues, issue => issue.Code == "exclusiveMaximum" && issue.Path == "$[2]");
    }

    [Fact]
    public void Validate_UsesUnicodeScalarLengthAndReportsUnsupportedComposition()
    {
        var schema = Schema("string", minLength: 2,
            oneOf: [Schema("string"), Schema("null")]);

        using var document = JsonDocument.Parse("\"😀\"");
        var issues = ApiSchemaValidator.Validate(document.RootElement, schema);

        Assert.Contains(issues, issue => issue.Code == "minLength" && issue.IsError);
        Assert.Contains(issues, issue => issue.Code == "composition" && !issue.IsError);
    }

    [Fact]
    public void Validate_EnforcesTypedEnumsAndSchemaValuedAdditionalProperties()
    {
        using var enumValue = JsonDocument.Parse("7");
        var enumSchema = Schema("integer", enumValues: [enumValue.RootElement.Clone()]);
        using var accepted = JsonDocument.Parse("7");
        using var rejected = JsonDocument.Parse("\"7\"");

        Assert.Empty(ApiSchemaValidator.Validate(accepted.RootElement, enumSchema));
        Assert.Contains(ApiSchemaValidator.Validate(rejected.RootElement, enumSchema),
            issue => issue.Code == "type" && issue.IsError);

        var objectSchema = Schema(
            "object",
            additionalPropertiesSchema: Schema("integer", exclusiveMinimum: 0));
        using var objectValue = JsonDocument.Parse("""{"score":0}""");

        Assert.Contains(ApiSchemaValidator.Validate(objectValue.RootElement, objectSchema),
            issue => issue.Code == "exclusiveMinimum" && issue.Path == "$[\"score\"]");
    }


    [Fact]
    public void Validate_ReportsUnknownTypeAsUnsupported()
    {
        var schema = Schema("file");
        using var document = JsonDocument.Parse("\"payload\"");

        var issue = Assert.Single(ApiSchemaValidator.Validate(document.RootElement, schema));
        Assert.Equal("type-keyword", issue.Code);
        Assert.False(issue.IsError);
    }

    [Fact]
    public void Validate_BoundsTheNumberOfReportedFindings()
    {
        var required = Enumerable.Range(0, 300).Select(index => "field" + index).ToArray();
        var schema = Schema("object", required: required);
        using var document = JsonDocument.Parse("{}");

        var issues = ApiSchemaValidator.Validate(document.RootElement, schema);

        Assert.Equal(257, issues.Count);
        Assert.Equal("issue-limit", issues[^1].Code);
        Assert.False(issues[^1].IsError);
    }

    private static ApiSchemaDefinition Schema(
        string? type,
        IReadOnlyList<ApiSchemaPropertyDefinition>? properties = null,
        ApiSchemaDefinition? items = null,
        int? minLength = null,
        int? maxLength = null,
        int? minItems = null,
        int? maxItems = null,
        IReadOnlyList<string>? required = null,
        bool? nullable = null,
        bool? additionalPropertiesAllowed = null,
        decimal? exclusiveMinimum = null,
        decimal? exclusiveMaximum = null,
        IReadOnlyList<ApiSchemaDefinition>? oneOf = null,
        ApiSchemaDefinition? additionalPropertiesSchema = null,
        IReadOnlyList<JsonElement>? enumValues = null) =>
        new(
            type,
            null,
            nullable ?? false,
            [],
            properties ?? [],
            items,
            null,
            null,
            minLength,
            maxLength,
            minItems,
            maxItems,
            required ?? [],
            null,
            EnumValues: enumValues,
            OneOf: oneOf,
            AdditionalPropertiesAllowed: additionalPropertiesAllowed,
            AdditionalPropertiesSchema: additionalPropertiesSchema,
            ExclusiveMinimum: exclusiveMinimum,
            ExclusiveMaximum: exclusiveMaximum);
}
