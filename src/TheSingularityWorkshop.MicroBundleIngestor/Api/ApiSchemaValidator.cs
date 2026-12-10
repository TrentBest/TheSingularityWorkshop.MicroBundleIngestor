using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace TheSingularityWorkshop.MicroBundleIngestor.Api;

/// <summary>
/// Evaluates the bounded structural JSON Schema subset preserved by the ingestor.
/// Composition keywords are evaluated where their branch results are conclusive;
/// dialect-specific and discriminator-driven semantics remain explicit unsupported findings.
/// </summary>
public static class ApiSchemaValidator
{
    private const int MaximumDepth = 3;
    private const int MaximumIssues = 256;
    private static readonly TimeSpan PatternTimeout = TimeSpan.FromMilliseconds(100);

    public static IReadOnlyList<ApiSchemaValidationIssue> Validate(
        JsonElement instance,
        ApiSchemaDefinition schema)
    {
        ArgumentNullException.ThrowIfNull(schema);
        var issues = new List<ApiSchemaValidationIssue>();
        ValidateNode(instance, schema, "$", 0, issues);
        return issues;
    }

    private static void ValidateNode(
        JsonElement instance,
        ApiSchemaDefinition schema,
        string path,
        int depth,
        List<ApiSchemaValidationIssue> issues)
    {
        if (depth > MaximumDepth)
        {
            AddUnsupported(issues, "schema-depth", path,
                "Validation stopped at the maximum supported schema depth.");
            return;
        }

        IReadOnlyList<string> types = schema.Types is { Count: > 0 }
            ? schema.Types
            : schema.Type is null ? Array.Empty<string>() : [schema.Type];

        ValidateComposition(instance, schema, path, depth, issues);

        if (schema.Discriminator is not null)
            AddUnsupported(issues, "discriminator", path,
                "Discriminator mappings are preserved; discriminator-driven subtype selection is not performed.");

        if (!string.IsNullOrWhiteSpace(schema.Format))
            AddUnsupported(issues, "format", path,
                $"Format '{schema.Format}' is preserved but format-specific validation is not performed.");

        if (instance.ValueKind == JsonValueKind.Null && schema.Nullable)
            return;

        var supportedTypes = types.Where(IsSupportedType).ToArray();
        if (supportedTypes.Length != types.Count)
            AddUnsupported(issues, "type-keyword", path,
                "One or more declared type names are not recognized by this validator.");

        if (types.Count > 0 && supportedTypes.Length == 0)
            return;

        if (supportedTypes.Length > 0 && !supportedTypes.Any(type => MatchesType(instance, type)))
        {
            AddError(issues, "type", path,
                $"Expected {string.Join(" or ", supportedTypes)} but found {instance.ValueKind}.");
            return;
        }

        var enumValues = schema.EnumValues ?? [];
        if (enumValues.Count > 0 && !enumValues.Any(value => JsonElement.DeepEquals(value, instance)))
            AddError(issues, "enum", path, "Value is not one of the declared JSON enum values.");
        else if (enumValues.Count == 0 && schema.AllowedValues.Count > 0 &&
                 (instance.ValueKind != JsonValueKind.String ||
                  !schema.AllowedValues.Contains(instance.GetString(), StringComparer.Ordinal)))
            AddError(issues, "enum", path, "Value is not one of the declared string enum values.");

        switch (instance.ValueKind)
        {
            case JsonValueKind.Number:
                ValidateNumber(instance, schema, path, issues);
                break;
            case JsonValueKind.String:
                ValidateString(instance.GetString() ?? string.Empty, schema, path, issues);
                break;
            case JsonValueKind.Array:
                ValidateArray(instance, schema, path, depth, issues);
                break;
            case JsonValueKind.Object:
                ValidateObject(instance, schema, path, depth, issues);
                break;
        }
    }

    private static void ValidateComposition(
        JsonElement instance,
        ApiSchemaDefinition schema,
        string path,
        int depth,
        List<ApiSchemaValidationIssue> issues)
    {
        if (schema.AllOf is { Count: > 0 } allOf)
        {
            foreach (var branch in allOf)
                ValidateNode(instance, branch, path, depth + 1, issues);
        }

        if (schema.AnyOf is { Count: > 0 } anyOf)
        {
            var outcomes = anyOf.Select(branch => EvaluateBranch(instance, branch, path, depth)).ToArray();
            if (!outcomes.Any(outcome => outcome.IsConclusiveMatch))
            {
                if (outcomes.Any(outcome => outcome.IsUnresolved))
                    AddUnsupported(issues, "anyOf", path,
                        "No anyOf branch was proven valid; at least one branch contains unsupported validation semantics.");
                else
                    AddError(issues, "anyOf", path, "The instance does not match any anyOf branch.");
            }
        }

        if (schema.OneOf is { Count: > 0 } oneOf)
        {
            var outcomes = oneOf.Select(branch => EvaluateBranch(instance, branch, path, depth)).ToArray();
            var matches = outcomes.Count(outcome => outcome.IsConclusiveMatch);
            var unresolved = outcomes.Any(outcome => outcome.IsUnresolved);

            if (matches > 1)
                AddError(issues, "oneOf", path, "The instance matches more than one oneOf branch.");
            else if (unresolved)
                AddUnsupported(issues, "oneOf", path,
                    "oneOf uniqueness cannot be determined because one or more branches contain unsupported validation semantics.");
            else if (matches == 0)
                AddError(issues, "oneOf", path, "The instance does not match exactly one oneOf branch.");
        }

        if (schema.Not is not null)
        {
            var outcome = EvaluateBranch(instance, schema.Not, path, depth);
            if (outcome.IsConclusiveMatch)
                AddError(issues, "not", path, "The instance matches a schema that is explicitly negated by not.");
            else if (outcome.IsUnresolved)
                AddUnsupported(issues, "not", path,
                    "The not constraint cannot be determined because its schema contains unsupported validation semantics.");
        }
    }

    private static SchemaBranchOutcome EvaluateBranch(
        JsonElement instance,
        ApiSchemaDefinition schema,
        string path,
        int depth)
    {
        var branchIssues = new List<ApiSchemaValidationIssue>();
        ValidateNode(instance, schema, path, depth + 1, branchIssues);
        var hasError = branchIssues.Any(issue => issue.IsError);
        var hasUnsupported = branchIssues.Any(issue => !issue.IsError);
        return new SchemaBranchOutcome(!hasError && !hasUnsupported, !hasError && hasUnsupported);
    }

    private readonly record struct SchemaBranchOutcome(bool IsConclusiveMatch, bool IsUnresolved);

    private static void ValidateNumber(
        JsonElement instance,
        ApiSchemaDefinition schema,
        string path,
        List<ApiSchemaValidationIssue> issues)
    {
        if (!instance.TryGetDecimal(out var value))
        {
            AddUnsupported(issues, "numeric-range", path,
                "The numeric value is outside the decimal range supported by this validator.");
            return;
        }

        if (schema.Minimum is decimal minimum && value < minimum)
            AddError(issues, "minimum", path, $"Value must be greater than or equal to {minimum}.");
        if (schema.Maximum is decimal maximum && value > maximum)
            AddError(issues, "maximum", path, $"Value must be less than or equal to {maximum}.");
        if (schema.ExclusiveMinimum is decimal exclusiveMinimum && value <= exclusiveMinimum)
            AddError(issues, "exclusiveMinimum", path, $"Value must be greater than {exclusiveMinimum}.");
        if (schema.ExclusiveMaximum is decimal exclusiveMaximum && value >= exclusiveMaximum)
            AddError(issues, "exclusiveMaximum", path, $"Value must be less than {exclusiveMaximum}.");
    }

    private static void ValidateString(
        string value,
        ApiSchemaDefinition schema,
        string path,
        List<ApiSchemaValidationIssue> issues)
    {
        var length = value.EnumerateRunes().Count();
        if (schema.MinLength is int minLength && length < minLength)
            AddError(issues, "minLength", path, $"String must contain at least {minLength} Unicode scalar values.");
        if (schema.MaxLength is int maxLength && length > maxLength)
            AddError(issues, "maxLength", path, $"String must contain at most {maxLength} Unicode scalar values.");

        if (string.IsNullOrWhiteSpace(schema.Pattern))
            return;

        try
        {
            if (!Regex.IsMatch(value, schema.Pattern, RegexOptions.CultureInvariant, PatternTimeout))
                AddError(issues, "pattern", path, "String does not match the declared pattern.");
        }
        catch (ArgumentException)
        {
            AddUnsupported(issues, "pattern", path, "The declared regular expression is invalid for the .NET regex engine.");
        }
        catch (RegexMatchTimeoutException)
        {
            AddUnsupported(issues, "pattern-timeout", path, "Pattern evaluation exceeded the safety timeout.");
        }
    }

    private static void ValidateArray(
        JsonElement instance,
        ApiSchemaDefinition schema,
        string path,
        int depth,
        List<ApiSchemaValidationIssue> issues)
    {
        var items = instance.GetArrayLength();
        if (schema.MinItems is int minimum && items < minimum)
            AddError(issues, "minItems", path, $"Array must contain at least {minimum} items.");
        if (schema.MaxItems is int maximum && items > maximum)
            AddError(issues, "maxItems", path, $"Array must contain at most {maximum} items.");

        if (schema.Items is null)
            return;

        for (var index = 0; index < items; index++)
            ValidateNode(instance[index], schema.Items, $"{path}[{index}]", depth + 1, issues);
    }

    private static void ValidateObject(
        JsonElement instance,
        ApiSchemaDefinition schema,
        string path,
        int depth,
        List<ApiSchemaValidationIssue> issues)
    {
        var properties = instance.EnumerateObject().ToArray();
        if (schema.MinProperties is int minimum && properties.Length < minimum)
            AddError(issues, "minProperties", path, $"Object must contain at least {minimum} properties.");
        if (schema.MaxProperties is int maximum && properties.Length > maximum)
            AddError(issues, "maxProperties", path, $"Object must contain at most {maximum} properties.");

        foreach (var required in schema.RequiredProperties)
        {
            if (!instance.TryGetProperty(required, out _))
                AddError(issues, "required", AppendProperty(path, required),
                    $"Required property '{required}' is missing.");
        }

        foreach (var property in properties)
        {
            var propertyPath = AppendProperty(path, property.Name);
            var definition = schema.Properties.FirstOrDefault(candidate =>
                string.Equals(candidate.Name, property.Name, StringComparison.Ordinal));
            if (definition is not null)
            {
                ValidateNode(property.Value, definition.Schema, propertyPath, depth + 1, issues);
                continue;
            }

            if (schema.AdditionalPropertiesAllowed == false)
                AddError(issues, "additionalProperties", propertyPath, "Additional properties are not allowed.");
            else if (schema.AdditionalPropertiesSchema is not null)
                ValidateNode(property.Value, schema.AdditionalPropertiesSchema, propertyPath, depth + 1, issues);
        }
    }

    private static bool IsSupportedType(string type) =>
        type is "null" or "object" or "array" or "string" or "boolean" or "integer" or "number";

    private static bool MatchesType(JsonElement value, string type) => type switch
    {
        "null" => value.ValueKind == JsonValueKind.Null,
        "object" => value.ValueKind == JsonValueKind.Object,
        "array" => value.ValueKind == JsonValueKind.Array,
        "string" => value.ValueKind == JsonValueKind.String,
        "boolean" => value.ValueKind is JsonValueKind.True or JsonValueKind.False,
        "integer" => value.ValueKind == JsonValueKind.Number &&
                     value.TryGetDecimal(out var integer) && decimal.Truncate(integer) == integer,
        "number" => value.ValueKind == JsonValueKind.Number,
        _ => true
    };

    private static string AppendProperty(string path, string name) =>
        path + "[\"" + name.Replace("\\", "\\\\", StringComparison.Ordinal)
            .Replace("\"", "\\\"", StringComparison.Ordinal) + "\"]";

    private static void AddError(
        List<ApiSchemaValidationIssue> issues, string code, string path, string message) =>
        AddIssue(issues, new ApiSchemaValidationIssue(code, path, message, true));

    private static void AddUnsupported(
        List<ApiSchemaValidationIssue> issues, string code, string path, string message) =>
        AddIssue(issues, new ApiSchemaValidationIssue(code, path, message, false));

    private static void AddIssue(
        List<ApiSchemaValidationIssue> issues,
        ApiSchemaValidationIssue issue)
    {
        if (issues.Count < MaximumIssues)
        {
            issues.Add(issue);
            return;
        }

        if (issues.Count == MaximumIssues)
            issues.Add(new ApiSchemaValidationIssue(
                "issue-limit", "$", "Further findings were omitted after the 256-issue safety limit.", false));
    }
}

public sealed record ApiSchemaValidationIssue(
    string Code,
    string Path,
    string Message,
    bool IsError);
