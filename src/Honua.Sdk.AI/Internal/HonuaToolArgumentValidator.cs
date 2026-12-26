// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Globalization;
using System.Text.Json;
using Honua.Sdk.AI.Safety;

namespace Honua.Sdk.AI.Internal;

internal static class HonuaToolArgumentValidator
{
    private static readonly string[] KeywordsThatDeclareMoreArguments =
        ["patternProperties", "allOf", "anyOf", "oneOf", "if", "$ref", "$dynamicRef", "dependentSchemas", "propertyNames"];

    private static readonly JsonElement Null = JsonElement.Parse("null");

    internal static void Require(string toolName, JsonElement schema, IReadOnlyDictionary<string, JsonElement> arguments)
    {
        var problems = FindProblems(schema, arguments).ToArray();
        if (problems.Length == 0)
        {
            return;
        }

        throw new HonuaAgentSafetyViolation(new HonuaSafetyViolationInfo
        {
            ViolationCode = HonuaSafetyViolationCode.InvalidArgument,
            ToolName = toolName,
            Message = $"{string.Join(' ', problems)} {DescribeArguments(toolName, schema)}",
            Guidance = "Correct the arguments and call the tool again. No request was sent.",
        });
    }

    private static IEnumerable<string> FindProblems(JsonElement schema, IReadOnlyDictionary<string, JsonElement> arguments)
    {
        var declared = DeclaredNames(schema).ToArray();
        var unknown = AcceptsUndeclaredArguments(schema)
            ? []
            : arguments.Keys.Where(name =>
                !TryGetPropertySchema(schema, name, out _) && name != HonuaAgentSafetyPolicy.ConfirmationTokenArgument);
        return FindMemberProblems(string.Empty, schema, arguments)
            .Concat(unknown.Select(name => FormatUnknownArgument(name, declared)));
    }

    // Many servers leave additionalProperties out, so a list of declared arguments counts as complete unless the schema says otherwise.
    private static bool AcceptsUndeclaredArguments(JsonElement schema)
    {
        if (TryGetMember(schema, "additionalProperties", out var additional))
        {
            return additional.ValueKind != JsonValueKind.False;
        }

        return !DeclaredNames(schema).Any()
            || KeywordsThatDeclareMoreArguments.Any(keyword => TryGetMember(schema, keyword, out _));
    }

    private static IEnumerable<string> FindValueProblems(string path, JsonElement schema, JsonElement value)
    {
        if (!MatchesType(schema, value, out var expectedType))
        {
            return [$"Argument '{path}' must be of type {expectedType}."];
        }

        if (TryGetMember(schema, "enum", out var choices)
            && choices.ValueKind == JsonValueKind.Array
            && !choices.EnumerateArray().Any(choice => JsonElement.DeepEquals(choice, value)))
        {
            return [$"Argument '{path}' must be one of {choices.GetRawText()}."];
        }

        return value.ValueKind switch
        {
            JsonValueKind.Number => FindRangeProblems(path, schema, value.GetDouble()),
            JsonValueKind.Array => FindItemProblems(path, schema, value),
            JsonValueKind.Object => FindObjectProblems(path, schema, value),
            _ => [],
        };
    }

    private static IEnumerable<string> FindRangeProblems(string path, JsonElement schema, double value)
    {
        if (!double.IsFinite(value))
        {
            yield return $"Argument '{path}' is too large.";
            yield break;
        }

        if (TryGetNumber(schema, "minimum", out var minimum) && value < minimum)
        {
            yield return string.Create(CultureInfo.InvariantCulture, $"Argument '{path}' must be at least {minimum}.");
        }

        if (TryGetNumber(schema, "maximum", out var maximum) && value > maximum)
        {
            yield return string.Create(CultureInfo.InvariantCulture, $"Argument '{path}' must be at most {maximum}.");
        }
    }

    private static IEnumerable<string> FindItemProblems(string path, JsonElement schema, JsonElement value)
    {
        var count = value.GetArrayLength();
        if (TryGetNumber(schema, "minItems", out var minItems) && count < minItems)
        {
            yield return string.Create(CultureInfo.InvariantCulture, $"Argument '{path}' must contain at least {minItems} item(s).");
        }

        if (TryGetNumber(schema, "maxItems", out var maxItems) && count > maxItems)
        {
            yield return string.Create(CultureInfo.InvariantCulture, $"Argument '{path}' must contain at most {maxItems} item(s).");
        }

        if (!TryGetMember(schema, "items", out var itemSchema))
        {
            yield break;
        }

        var index = 0;
        foreach (var item in value.EnumerateArray())
        {
            foreach (var problem in FindValueProblems($"{path}[{index}]", itemSchema, item))
            {
                yield return problem;
            }

            index++;
        }
    }

    private static IEnumerable<string> FindObjectProblems(string path, JsonElement schema, JsonElement value)
    {
        var members = value.EnumerateObject()
            .GroupBy(static member => member.Name, StringComparer.Ordinal)
            .ToDictionary(static repeated => repeated.Key, static repeated => repeated.Last().Value, StringComparer.Ordinal);
        var isClosed = TryGetMember(schema, "additionalProperties", out var additional)
            && additional.ValueKind == JsonValueKind.False
            && !TryGetMember(schema, "patternProperties", out _);
        var declared = DeclaredNames(schema).ToArray();
        var unknown = isClosed ? members.Keys.Where(name => !TryGetPropertySchema(schema, name, out _)) : [];
        return FindMemberProblems($"{path}.", schema, members)
            .Concat(unknown.Select(name => FormatUnknownArgument($"{path}.{name}", declared, name)));
    }

    private static IEnumerable<string> FindMemberProblems(string prefix, JsonElement schema, IReadOnlyDictionary<string, JsonElement> members)
    {
        var missing = RequiredNames(schema)
            .Where(name => !members.TryGetValue(name, out var value) || (value.ValueKind == JsonValueKind.Null && !AcceptsNull(schema, name)))
            .Select(name => $"Argument '{prefix}{name}' is required.");
        var invalid = members
            .Where(static member => member.Value.ValueKind != JsonValueKind.Null)
            .SelectMany(member => TryGetPropertySchema(schema, member.Key, out var memberSchema)
                ? FindValueProblems($"{prefix}{member.Key}", memberSchema, member.Value)
                : []);
        return missing.Concat(invalid);
    }

    private static bool AcceptsNull(JsonElement schema, string name)
        => !TryGetPropertySchema(schema, name, out var propertySchema)
            || !FindValueProblems(name, propertySchema, Null).Any();

    private static bool MatchesType(JsonElement schema, JsonElement value, out string expectedType)
    {
        string[] allowed = TryGetMember(schema, "type", out var type)
            ? type.ValueKind switch
            {
                JsonValueKind.String => [type.GetString()!],
                JsonValueKind.Array => type.EnumerateArray().Select(static name => name.ToString()).ToArray(),
                _ => [],
            }
            : [];
        expectedType = string.Join(" or ", allowed);
        return allowed.Length == 0 || allowed.Any(name => IsOfType(value, name));
    }

    private static bool IsOfType(JsonElement value, string type) => type switch
    {
        "string" => value.ValueKind == JsonValueKind.String,
        "boolean" => value.ValueKind is JsonValueKind.True or JsonValueKind.False,
        "number" => value.ValueKind == JsonValueKind.Number,
        "integer" => value.ValueKind == JsonValueKind.Number && value.GetRawText().All(static symbol => char.IsAsciiDigit(symbol) || symbol == '-'),
        "array" => value.ValueKind == JsonValueKind.Array,
        "object" => value.ValueKind == JsonValueKind.Object,
        "null" => value.ValueKind == JsonValueKind.Null,
        _ => true,
    };

    private static string FormatUnknownArgument(string displayName, string[] candidates, string? rawName = null)
    {
        var match = SuggestClosest(rawName ?? displayName, candidates);
        return match is null
            ? $"Unknown argument '{displayName}'."
            : $"Unknown argument '{displayName}'. Did you mean '{match}'?";
    }

    private static string? SuggestClosest(string name, string[] candidates)
    {
        if (string.IsNullOrEmpty(name) || candidates.Length == 0)
        {
            return null;
        }

        string? best = null;
        var bestDistance = Math.Max(2, name.Length / 2) + 1;
        foreach (var candidate in candidates)
        {
            var distance = EditDistance(name, candidate);
            if (distance < bestDistance)
            {
                bestDistance = distance;
                best = candidate;
            }
        }

        return best;
    }

    private static int EditDistance(string source, string target)
    {
        var prev = new int[target.Length + 1];
        var curr = new int[target.Length + 1];
        for (var j = 0; j <= target.Length; j++)
        {
            prev[j] = j;
        }

        for (var i = 1; i <= source.Length; i++)
        {
            curr[0] = i;
            for (var j = 1; j <= target.Length; j++)
            {
                var cost = char.ToLowerInvariant(source[i - 1]) == char.ToLowerInvariant(target[j - 1]) ? 0 : 1;
                curr[j] = Math.Min(Math.Min(curr[j - 1] + 1, prev[j] + 1), prev[j - 1] + cost);
            }

            (prev, curr) = (curr, prev);
        }

        return prev[target.Length];
    }

    private static string DescribeArguments(string toolName, JsonElement schema)
    {
        var required = RequiredNames(schema).ToHashSet(StringComparer.Ordinal);
        var names = DeclaredNames(schema)
            .Select(name => required.Contains(name) ? $"{name} (required)" : name)
            .ToArray();
        return names.Length == 0
            ? $"Tool '{toolName}' takes no arguments."
            : $"Valid arguments of '{toolName}': {string.Join(", ", names)}.";
    }

    private static IEnumerable<string> DeclaredNames(JsonElement schema)
        => TryGetMember(schema, "properties", out var properties) && properties.ValueKind == JsonValueKind.Object
            ? properties.EnumerateObject().Select(static property => property.Name)
            : [];

    private static IEnumerable<string> RequiredNames(JsonElement schema)
        => TryGetMember(schema, "required", out var required) && required.ValueKind == JsonValueKind.Array
            ? required.EnumerateArray().Select(static name => name.ToString())
            : [];

    private static bool TryGetPropertySchema(JsonElement schema, string name, out JsonElement propertySchema)
    {
        propertySchema = default;
        return TryGetMember(schema, "properties", out var properties) && TryGetMember(properties, name, out propertySchema);
    }

    private static bool TryGetNumber(JsonElement schema, string keyword, out double number)
    {
        number = 0;
        return TryGetMember(schema, keyword, out var limit)
            && limit.ValueKind == JsonValueKind.Number
            && limit.TryGetDouble(out number);
    }

    private static bool TryGetMember(JsonElement container, string name, out JsonElement member)
    {
        member = default;
        return container.ValueKind == JsonValueKind.Object && container.TryGetProperty(name, out member);
    }
}
