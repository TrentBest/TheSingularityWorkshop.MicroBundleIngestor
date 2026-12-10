using System.Text.Json;
using TheSingularityWorkshop.MicroBundleIngestor.Api;
using Xunit;

namespace TheSingularityWorkshop.MicroBundleIngestor.Tests;

public sealed class ApiSchemaCompositionTests
{
    [Fact]
    public void Validate_EvaluatesAllOfAsConjunction()
    {
        var schema = Schema("object", allOf:
        [
            Schema("object", required: ["id"]),
            Schema("object", properties:
                [new ApiSchemaPropertyDefinition("id", Schema("integer"))])
        ]);

        using var valid = JsonDocument.Parse("""{"id":42}""");
        using var invalid = JsonDocument.Parse("""{"id":"forty-two"}""");

        Assert.Empty(ApiSchemaValidator.Validate(valid.RootElement, schema));
        Assert.Contains(ApiSchemaValidator.Validate(invalid.RootElement, schema),
            issue => issue.Code == "type" && issue.Path == "$[\"id\"]" && issue.IsError);
    }

    [Fact]
    public void Validate_EvaluatesAnyOfAndOneOfBranchCardinality()
    {
        var anyOf = Schema(anyOf:
        [
            Schema("string", minLength: 3),
            Schema("integer")
        ]);
        var oneOf = Schema(oneOf:
        [
            Schema("string"),
            Schema("string", allowedValues: ["x"])
        ]);

        using var acceptedAny = JsonDocument.Parse("7");
        using var rejectedAny = JsonDocument.Parse("\"ok\"");
        using var exactlyOne = JsonDocument.Parse("\"other\"");
        using var multiple = JsonDocument.Parse("\"x\"");

        Assert.Empty(ApiSchemaValidator.Validate(acceptedAny.RootElement, anyOf));
        Assert.Contains(ApiSchemaValidator.Validate(rejectedAny.RootElement, anyOf),
            issue => issue.Code == "anyOf" && issue.IsError);
        Assert.Empty(ApiSchemaValidator.Validate(exactlyOne.RootElement, oneOf));
        Assert.Contains(ApiSchemaValidator.Validate(multiple.RootElement, oneOf),
            issue => issue.Code == "oneOf" && issue.IsError);
    }

    [Fact]
    public void Validate_EvaluatesNotAndKeepsUnsupportedBranchSemanticsVisible()
    {
        var negatedString = Schema(not: Schema("string"));
        var unresolvedAnyOf = Schema(anyOf:
        [
            Schema("string", format: "uuid"),
            Schema("integer")
        ]);

        using var stringValue = JsonDocument.Parse("\"hello\"");
        using var numberValue = JsonDocument.Parse("9");

        Assert.Contains(ApiSchemaValidator.Validate(stringValue.RootElement, negatedString),
            issue => issue.Code == "not" && issue.IsError);
        Assert.Empty(ApiSchemaValidator.Validate(numberValue.RootElement, negatedString));

        var issues = ApiSchemaValidator.Validate(stringValue.RootElement, unresolvedAnyOf);
        Assert.Contains(issues, issue => issue.Code == "anyOf" && !issue.IsError);
        Assert.DoesNotContain(issues, issue => issue.Code == "anyOf" && issue.IsError);
    }

    private static ApiSchemaDefinition Schema(
        string? type = null,
        IReadOnlyList<ApiSchemaPropertyDefinition>? properties = null,
        IReadOnlyList<string>? required = null,
        int? minLength = null,
        IReadOnlyList<string>? allowedValues = null,
        string? format = null,
        IReadOnlyList<ApiSchemaDefinition>? allOf = null,
        IReadOnlyList<ApiSchemaDefinition>? oneOf = null,
        IReadOnlyList<ApiSchemaDefinition>? anyOf = null,
        ApiSchemaDefinition? not = null) =>
        new(
            type,
            format,
            false,
            allowedValues ?? [],
            properties ?? [],
            null,
            null,
            null,
            minLength,
            null,
            null,
            null,
            required ?? [],
            null,
            AllOf: allOf,
            OneOf: oneOf,
            AnyOf: anyOf,
            Not: not);
}
