// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Globalization;
using System.Text.Json;
using Honua.Sdk.Processes.Models;

namespace Honua.Sdk.Processes.Authoring;

/// <summary>
/// Maps authoring value types and artifact kinds onto OGC API Processes JSON Schema
/// fragments, matching the shapes the Honua Server emits in its process descriptions.
/// </summary>
internal static class HonuaProcessSchemaFactory
{
    private const string WkbMediaType = "application/wkb";

    /// <summary>
    /// Builds the JSON Schema fragment for an input parameter value type.
    /// </summary>
    public static HonuaProcessIoSchema ForValueType(HonuaProcessParameterValueType valueType) => valueType switch
    {
        HonuaProcessParameterValueType.Text => new HonuaProcessIoSchema { Type = "string" },
        HonuaProcessParameterValueType.WholeNumber => new HonuaProcessIoSchema { Type = "integer" },
        HonuaProcessParameterValueType.FloatingPoint => new HonuaProcessIoSchema { Type = "number" },
        HonuaProcessParameterValueType.Flag => new HonuaProcessIoSchema { Type = "boolean" },
        HonuaProcessParameterValueType.Wkb => new HonuaProcessIoSchema { Type = "string", ContentMediaType = WkbMediaType },
        HonuaProcessParameterValueType.WkbArray => new HonuaProcessIoSchema { Type = "array", ContentMediaType = WkbMediaType },
        HonuaProcessParameterValueType.Srid => new HonuaProcessIoSchema { Type = "integer" },
        HonuaProcessParameterValueType.LayerId => new HonuaProcessIoSchema { Type = "string" },
        _ => new HonuaProcessIoSchema { Type = "string" }
    };

    public static JsonElement ToJsonArray(HonuaProcessParameter parameter, IReadOnlyList<string> values) =>
        JsonElement.Parse($"[{string.Join(",", values.Select(value => ToJson(parameter, value).GetRawText()))}]");

    public static JsonElement ToJson(HonuaProcessParameter parameter, string value) => parameter.ValueType switch
    {
        HonuaProcessParameterValueType.WholeNumber or HonuaProcessParameterValueType.Srid =>
            long.TryParse(value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var whole)
                ? JsonElement.Parse(whole.ToString(CultureInfo.InvariantCulture))
                : throw WrongType(parameter, value),
        HonuaProcessParameterValueType.FloatingPoint =>
            double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var number) && double.IsFinite(number)
                ? JsonElement.Parse(number.ToString("R", CultureInfo.InvariantCulture))
                : throw WrongType(parameter, value),
        HonuaProcessParameterValueType.Flag =>
            bool.TryParse(value, out var flag) ? JsonElement.Parse(flag ? "true" : "false") : throw WrongType(parameter, value),
        _ => HonuaLayerDestination.SerializeString(value)
    };

    private static InvalidOperationException WrongType(HonuaProcessParameter parameter, string value) =>
        new($"'{value}' is not a {parameter.ValueType} value for parameter '{parameter.Name}'.");

    /// <summary>
    /// Builds the JSON Schema fragment for an output artifact kind.
    /// </summary>
    public static HonuaProcessIoSchema ForArtifactKind(HonuaProcessArtifactKind artifactKind) => artifactKind switch
    {
        HonuaProcessArtifactKind.Scalar => new HonuaProcessIoSchema { Type = "string" },
        _ => new HonuaProcessIoSchema { Type = "object" }
    };
}
