// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Text;
using System.Text.Json;

namespace Honua.Sdk.Abstractions.Plugins;

internal static class HonuaPluginDefaultValues
{
    private const string DefaultsPath = "$.configuration.defaults";

    public static IEnumerable<(string Code, string Problem, string Path)> ProblemsOf(HonuaPluginConfigurationEnvelope configuration)
    {
        foreach (var (key, value) in configuration.Defaults)
        {
            var field = configuration.Fields.FirstOrDefault(field => string.Equals(field?.Key, key, StringComparison.OrdinalIgnoreCase));
            if (field is not null && ProblemOf(field, value) is { } problem)
            {
                yield return (HonuaPluginValidationCodes.InvalidDefaultValue, problem, $"{DefaultsPath}.{field.Key}");
            }
        }

        if (SerializedSizeOf(configuration.Defaults) > configuration.MaxSerializedBytes)
        {
            yield return (
                HonuaPluginValidationCodes.UnsafeConfigurationEnvelope,
                "Configuration defaults are larger than the declared maximum size.",
                DefaultsPath);
        }
    }

    private static string? ProblemOf(HonuaPluginConfigurationField field, JsonElement value)
    {
        if (value.ValueKind == JsonValueKind.Undefined)
        {
            return "Configuration default has no value.";
        }

        var text = value.ValueKind == JsonValueKind.String ? value.GetString()! : value.GetRawText();
        return field switch
        {
            _ when !HasDeclaredType(field.Type, value) => "Configuration default does not have the type of its field.",
            { MaxLength: { } maxLength } when text.Length > maxLength => "Configuration default is longer than its field allows.",
            { AllowedValues.Count: > 0 } when !field.AllowedValues.Contains(text, StringComparer.Ordinal) =>
                "Configuration default is not one of the allowed values of its field.",
            _ => null,
        };
    }

    private static bool HasDeclaredType(string? type, JsonElement value) => type switch
    {
        HonuaPluginConfigurationTypes.Text or HonuaPluginConfigurationTypes.Enum => value.ValueKind == JsonValueKind.String,
        HonuaPluginConfigurationTypes.Numeric => value.ValueKind == JsonValueKind.Number,
        HonuaPluginConfigurationTypes.Bool => value.ValueKind is JsonValueKind.True or JsonValueKind.False,
        HonuaPluginConfigurationTypes.Uri => value.ValueKind == JsonValueKind.String && Uri.TryCreate(value.GetString(), UriKind.Absolute, out _),
        _ => true,
    };

    private static int SerializedSizeOf(IEnumerable<KeyValuePair<string, JsonElement>> defaults)
    {
        const int quotesColonAndComma = 4;
        var members = defaults.Where(value => value.Value.ValueKind != JsonValueKind.Undefined).Sum(value => Encoding.UTF8.GetByteCount(value.Key) + Encoding.UTF8.GetByteCount(value.Value.GetRawText()) + quotesColonAndComma);
        return members == 0 ? 2 : members + 1;
    }
}
