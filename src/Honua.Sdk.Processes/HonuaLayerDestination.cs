// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Globalization;
using System.Text.Json;

namespace Honua.Sdk.Processes;

/// <summary>Catalog layer write mode for governed geoprocessing persistence.</summary>
public enum HonuaLayerLoadMode
{
    /// <summary>Append output features to the destination layer.</summary>
    Append = 0,

    /// <summary>Replace existing features in the destination layer.</summary>
    Replace = 1,

    /// <summary>Upsert output features by matching configured key fields.</summary>
    Upsert = 2
}

/// <summary>Optional schema, column, key, and load-mode settings for <see cref="HonuaLayerDestination"/>.</summary>
public sealed record HonuaLayerDestinationOptions
{
    /// <summary>Write mode for the sink persistence step.</summary>
    public HonuaLayerLoadMode LoadMode { get; init; } = HonuaLayerLoadMode.Append;

    /// <summary>Key field names required when <see cref="LoadMode"/> is <see cref="HonuaLayerLoadMode.Upsert"/>.</summary>
    public IReadOnlyList<string> KeyFields { get; init; } = [];

    /// <summary>Target database schema identifier.</summary>
    public string Schema { get; init; } = "public";

    /// <summary>Target geometry column identifier.</summary>
    public string GeometryColumn { get; init; } = "geom";

    /// <summary>Optional caller-supplied batch identifier.</summary>
    public string? BatchId { get; init; }
}

/// <summary>Typed governed catalog destination for <c>sink.honua-layer</c> persistence.</summary>
public sealed record HonuaLayerDestination
{
    private HonuaLayerDestination(string layer, int targetSrid, HonuaLayerDestinationOptions options)
    {
        Layer = layer;
        TargetSrid = targetSrid;
        LoadMode = options.LoadMode;
        KeyFields = options.KeyFields;
        Schema = options.Schema;
        GeometryColumn = options.GeometryColumn;
        BatchId = options.BatchId;
    }

    /// <summary>Target catalog layer identifier.</summary>
    public string Layer { get; }

    /// <summary>Target positive numeric SRID.</summary>
    public int TargetSrid { get; }

    /// <summary>Persistence load mode.</summary>
    public HonuaLayerLoadMode LoadMode { get; }

    /// <summary>Key field names used for upsert conflict matching.</summary>
    public IReadOnlyList<string> KeyFields { get; }

    /// <summary>Target schema name.</summary>
    public string Schema { get; }

    /// <summary>Target geometry column name.</summary>
    public string GeometryColumn { get; }

    /// <summary>Optional batch identifier.</summary>
    public string? BatchId { get; }

    /// <summary>Creates a validated catalog layer destination.</summary>
    public static HonuaLayerDestination Create(
        string layer,
        int targetSrid,
        HonuaLayerDestinationOptions? options = null)
    {
        ValidateIdentifier(layer, nameof(layer));
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(targetSrid, 0);

        var resolved = options ?? new HonuaLayerDestinationOptions();
        ValidateIdentifier(resolved.Schema, nameof(options));
        ValidateIdentifier(resolved.GeometryColumn, nameof(options));
        var normalizedKeys = ValidateKeyFields(resolved.LoadMode, resolved.KeyFields);

        return new HonuaLayerDestination(
            layer,
            targetSrid,
            resolved with { KeyFields = normalizedKeys });
    }

    /// <summary>Projects this destination onto canonical <c>sink.honua-layer</c> wire inputs.</summary>
    public IReadOnlyDictionary<string, JsonElement> ToInputs()
    {
        var inputs = new Dictionary<string, JsonElement>(StringComparer.Ordinal)
        {
            ["layer"] = SerializeString(Layer),
            ["targetSrid"] = SerializeString(TargetSrid.ToString(CultureInfo.InvariantCulture)),
            ["loadMode"] = SerializeString(FormatLoadMode(LoadMode)),
            ["schema"] = SerializeString(Schema),
            ["geometryColumn"] = SerializeString(GeometryColumn)
        };

        if (KeyFields.Count > 0)
        {
            inputs["keyFields"] = SerializeString(string.Join(",", KeyFields));
        }

        if (!string.IsNullOrWhiteSpace(BatchId))
        {
            inputs["batchId"] = SerializeString(BatchId);
        }

        return inputs;
    }

    internal static JsonElement SerializeString(string value)
        => JsonSerializer.SerializeToElement(value, ProcessesJsonContext.Default.String);

    private static string FormatLoadMode(HonuaLayerLoadMode mode) => mode switch
    {
        HonuaLayerLoadMode.Append => "append",
        HonuaLayerLoadMode.Replace => "replace",
        HonuaLayerLoadMode.Upsert => "upsert",
        _ => throw new ArgumentOutOfRangeException(nameof(mode), mode, "Unsupported load mode.")
    };

    private static string[] ValidateKeyFields(HonuaLayerLoadMode mode, IReadOnlyList<string>? keyFields)
    {
        var items = keyFields ?? [];
        if (mode == HonuaLayerLoadMode.Upsert && items.Count == 0)
        {
            throw new ArgumentException("Upsert load mode requires at least one key field.", nameof(keyFields));
        }

        var normalized = new string[items.Count];
        for (var i = 0; i < items.Count; i++)
        {
            var item = items[i];
            if (string.IsNullOrWhiteSpace(item))
            {
                throw new ArgumentException("Key field entries must be non-empty strings.", nameof(keyFields));
            }

            normalized[i] = item.Trim();
        }

        return normalized;
    }

    private static void ValidateIdentifier(string value, string paramName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(value, paramName);
        if (!IsIdentifierStart(value[0]))
        {
            throw new ArgumentException($"Identifier '{value}' must start with an ASCII letter or underscore.", paramName);
        }

        foreach (var ch in value)
        {
            if (!IsIdentifierPart(ch))
            {
                throw new ArgumentException($"Identifier '{value}' must contain only ASCII letters, digits, or underscores.", paramName);
            }
        }
    }

    private static bool IsIdentifierStart(char ch)
        => (ch >= 'A' && ch <= 'Z') || (ch >= 'a' && ch <= 'z') || ch == '_';

    private static bool IsIdentifierPart(char ch)
        => IsIdentifierStart(ch) || (ch >= '0' && ch <= '9');
}
