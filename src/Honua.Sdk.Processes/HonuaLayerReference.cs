// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Globalization;
using System.Text;
using System.Text.Json;
using Honua.Sdk.Abstractions.Features;
using Honua.Sdk.Processes.Models;

namespace Honua.Sdk.Processes;

/// <summary>Source kind represented by a <see cref="HonuaLayerReference"/>.</summary>
public enum HonuaLayerReferenceKind
{
    /// <summary>Inline GeoJSON FeatureCollection payload.</summary>
    InlineGeoJson = 0,

    /// <summary>Materialized query-result identifier.</summary>
    QueryResult = 1,

    /// <summary>Catalog layer identifier.</summary>
    CatalogLayer = 2,

    /// <summary>Upstream artifact or feature-stream URI reference.</summary>
    ArtifactRef = 3
}

/// <summary>Optional catalog layer selection filters applied to a <see cref="HonuaLayerReference"/>.</summary>
public sealed record HonuaLayerSelection
{
    /// <summary>Optional SQL WHERE filter expression.</summary>
    public string? Where { get; init; }

    /// <summary>Optional object identifiers to include.</summary>
    public IReadOnlyList<long>? ObjectIds { get; init; }

    /// <summary>Optional 4- or 6-coordinate bounding box filter.</summary>
    public IReadOnlyList<double>? Bbox { get; init; }

    /// <summary>Optional output field names to project.</summary>
    public IReadOnlyList<string>? OutFields { get; init; }
}

/// <summary>Typed reference to a feature layer input for OGC API Processes geoprocessing calls.</summary>
public sealed record HonuaLayerReference
{
    private const string EmptyFeatureCollection = """{"type":"FeatureCollection","features":[]}""";

    private HonuaLayerReference(HonuaLayerReferenceKind kind)
    {
        Kind = kind;
    }

    /// <summary>Source kind of this layer reference.</summary>
    public HonuaLayerReferenceKind Kind { get; }

    /// <summary>Inline GeoJSON FeatureCollection text when <see cref="Kind"/> is <see cref="HonuaLayerReferenceKind.InlineGeoJson"/>.</summary>
    public string? InlineGeoJson { get; init; }

    /// <summary>Materialized query-result identifier when <see cref="Kind"/> is <see cref="HonuaLayerReferenceKind.QueryResult"/>.</summary>
    public string? QueryResultId { get; init; }

    /// <summary>Catalog layer identifier when <see cref="Kind"/> is <see cref="HonuaLayerReferenceKind.CatalogLayer"/>.</summary>
    public int? LayerId { get; init; }

    /// <summary>Artifact, feature-stream, or data URI reference when <see cref="Kind"/> is <see cref="HonuaLayerReferenceKind.ArtifactRef"/>.</summary>
    public string? ArtifactReference { get; init; }

    /// <summary>Wire input key used for artifact references; defaults to <c>input</c>.</summary>
    public string InputKey { get; init; } = "input";

    /// <summary>Optional SQL filter expression for a catalog layer or query result.</summary>
    public string? Where { get; init; }

    /// <summary>Optional selection of a catalog layer. On inline or artifact features only an empty object ID list is accepted; it selects no rows.</summary>
    public HonuaLayerSelection? Selection { get; init; }

    /// <summary>Optional source coordinate reference system.</summary>
    public HonuaCrsReference? Crs { get; init; }

    /// <summary>Optional requested output coordinate reference system.</summary>
    public HonuaCrsReference? OutputCrs { get; init; }

    /// <summary>Creates a reference to a catalog layer identifier with optional selection and output CRS.</summary>
    public static HonuaLayerReference FromCatalogLayer(
        int layerId,
        HonuaLayerSelection? selection = null,
        HonuaCrsReference? outputCrs = null)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(layerId);
        return new HonuaLayerReference(HonuaLayerReferenceKind.CatalogLayer)
        {
            LayerId = layerId,
            Selection = selection,
            OutputCrs = outputCrs
        };
    }

    /// <summary>Creates a reference from an inline GeoJSON FeatureCollection JSON string.</summary>
    public static HonuaLayerReference FromGeoJson(string geoJsonFeatureCollection, HonuaCrsReference? crs = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(geoJsonFeatureCollection);
        using var document = JsonDocument.Parse(geoJsonFeatureCollection);
        ValidateFeatureCollection(document.RootElement);
        return new HonuaLayerReference(HonuaLayerReferenceKind.InlineGeoJson)
        {
            InlineGeoJson = document.RootElement.GetRawText(),
            Crs = crs
        };
    }

    /// <summary>Creates a reference from an inline GeoJSON FeatureCollection <see cref="JsonElement"/>.</summary>
    public static HonuaLayerReference FromGeoJson(JsonElement featureCollection, HonuaCrsReference? crs = null)
    {
        ValidateFeatureCollection(featureCollection);
        return new HonuaLayerReference(HonuaLayerReferenceKind.InlineGeoJson)
        {
            InlineGeoJson = featureCollection.GetRawText(),
            Crs = crs
        };
    }

    /// <summary>Creates a reference to a materialized query-result identifier.</summary>
    public static HonuaLayerReference FromQueryResult(string queryResultId, string? where = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(queryResultId);
        return new HonuaLayerReference(HonuaLayerReferenceKind.QueryResult)
        {
            QueryResultId = queryResultId.Trim(),
            Where = where
        };
    }

    /// <summary>Creates a reference from an upstream artifact or feature-stream reference string.</summary>
    public static HonuaLayerReference FromArtifact(
        string artifactReference,
        string inputKey = "input",
        HonuaCrsReference? crs = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(artifactReference);
        ArgumentException.ThrowIfNullOrWhiteSpace(inputKey);
        return new HonuaLayerReference(HonuaLayerReferenceKind.ArtifactRef)
        {
            ArtifactReference = artifactReference.Trim(),
            InputKey = inputKey.Trim(),
            Crs = crs
        };
    }

    /// <summary>Creates a downstream layer reference directly from an upstream OGC Processes results document.</summary>
    public static HonuaLayerReference FromResult(
        HonuaProcessResults results,
        string? outputId = null,
        HonuaCrsReference? crs = null)
    {
        ArgumentNullException.ThrowIfNull(results);
        var uri = ExtractResultUri(results.Outputs, outputId);
        return FromArtifact(uri, "input", crs);
    }

    /// <summary>Projects this layer reference onto canonical OGC API Processes wire inputs.</summary>
    public IReadOnlyDictionary<string, JsonElement> ToInputs()
    {
        var inputs = BuildPrimaryInputs();
        ApplySelectionInputs(inputs);
        ApplyRowFilters(inputs);
        ApplyCrsInputs(inputs);
        return inputs;
    }

    private void ApplyCrsInputs(Dictionary<string, JsonElement> inputs)
    {
        if (Crs is not null)
        {
            inputs["sourceCrs"] = HonuaLayerDestination.SerializeString(Crs.Code);
        }

        if (OutputCrs is not null)
        {
            inputs["outSrid"] = HonuaLayerDestination.SerializeString(OutputCrs.ToSridString());
        }
    }

    internal bool SelectsNoRows => Selection?.ObjectIds is { Count: 0 };

    private bool HoldsItsOwnFeatures => Kind is HonuaLayerReferenceKind.InlineGeoJson or HonuaLayerReferenceKind.ArtifactRef;

    private bool HasSelection => !string.IsNullOrWhiteSpace(Where) ||
        !string.IsNullOrWhiteSpace(Selection?.Where) ||
        Selection?.ObjectIds is not null ||
        Selection?.Bbox is { Count: > 0 } ||
        Selection?.OutFields is { Count: > 0 };

    internal string ToOverlayUri(string operationName = "Overlay or sink") => Kind switch
    {
        HonuaLayerReferenceKind.ArtifactRef when SelectsNoRows => EncodeGeoJsonDataUri(EmptyFeatureCollection),
        HonuaLayerReferenceKind.ArtifactRef when HasSelection => throw SelectionRefused(operationName),
        HonuaLayerReferenceKind.ArtifactRef when !string.IsNullOrWhiteSpace(ArtifactReference) => ArtifactReference,
        HonuaLayerReferenceKind.InlineGeoJson when !string.IsNullOrWhiteSpace(InlineGeoJson) => EncodeGeoJsonDataUri(ToFeatures(operationName)),
        _ => throw new ArgumentException(
            $"{operationName} inputs require an InlineGeoJson or ArtifactRef layer reference; got '{Kind}'.")
    };

    internal string ToFeatures(string operationName) =>
        SelectsNoRows ? EmptyFeatureCollection : HasSelection ? throw SelectionRefused(operationName) : InlineGeoJson!;

    private static ArgumentException SelectionRefused(string operationName) => new(
        $"{operationName} reads every row and field of an InlineGeoJson or ArtifactRef layer reference. " +
        "Select rows or fields of a catalog layer, or pass only the features to process.");

    internal Dictionary<string, JsonElement> ToManagedInputs(string operationName)
    {
        var inputs = new Dictionary<string, JsonElement>(StringComparer.Ordinal)
        {
            ["input"] = HonuaLayerDestination.SerializeString(ToOverlayUri(operationName))
        };
        ApplyCrsInputs(inputs);
        return inputs;
    }

    internal static string EncodeGeoJsonDataUri(string rawGeoJson)
        => "data:application/geo+json;base64," + Convert.ToBase64String(Encoding.UTF8.GetBytes(rawGeoJson));

    private Dictionary<string, JsonElement> BuildPrimaryInputs() => Kind switch
    {
        HonuaLayerReferenceKind.InlineGeoJson => new Dictionary<string, JsonElement>(StringComparer.Ordinal)
        {
            ["inputGeoJson"] = HonuaLayerDestination.SerializeString(SelectsNoRows ? EmptyFeatureCollection : InlineGeoJson!)
        },
        HonuaLayerReferenceKind.QueryResult => new Dictionary<string, JsonElement>(StringComparer.Ordinal)
        {
            ["queryResultId"] = HonuaLayerDestination.SerializeString(QueryResultId!)
        },
        HonuaLayerReferenceKind.CatalogLayer => new Dictionary<string, JsonElement>(StringComparer.Ordinal)
        {
            ["layerId"] = HonuaLayerDestination.SerializeString(LayerId!.Value.ToString(CultureInfo.InvariantCulture))
        },
        HonuaLayerReferenceKind.ArtifactRef => new Dictionary<string, JsonElement>(StringComparer.Ordinal)
        {
            [InputKey] = HonuaLayerDestination.SerializeString(
                SelectsNoRows ? EncodeGeoJsonDataUri(EmptyFeatureCollection) : ArtifactReference!)
        },
        _ => throw new InvalidOperationException($"Unsupported layer reference kind '{Kind}'.")
    };

    internal void ApplyRowFilters(Dictionary<string, JsonElement> inputs)
    {
        if (HoldsItsOwnFeatures && SelectsNoRows)
        {
            return;
        }

        var where = SelectsNoRows ? EmptySelection.SqlWhere : string.IsNullOrWhiteSpace(Where) ? Selection?.Where : Where;
        if (!string.IsNullOrWhiteSpace(where))
        {
            inputs["where"] = HonuaLayerDestination.SerializeString(where);
        }

        if (Selection?.ObjectIds is { Count: > 0 } objectIds)
        {
            var joined = string.Join(",", objectIds.Select(id => id.ToString(CultureInfo.InvariantCulture)));
            inputs["objectIds"] = HonuaLayerDestination.SerializeString(joined);
        }
    }

    private void ApplySelectionInputs(Dictionary<string, JsonElement> inputs)
    {
        if (Selection is null)
        {
            return;
        }

        if (Selection.Bbox is { Count: > 0 } bbox)
        {
            inputs["bbox"] = HonuaLayerDestination.SerializeString(FormatBbox(bbox));
        }

        if (Selection.OutFields is { Count: > 0 } outFields)
        {
            var fields = FormatFieldList(outFields);
            if (fields is not null)
            {
                inputs["outFields"] = HonuaLayerDestination.SerializeString(fields);
            }
        }
    }

    internal static string? FormatFieldList(IReadOnlyList<string>? fields, string separator = ",")
    {
        if (fields is null || fields.Count == 0)
        {
            return null;
        }

        var cleaned = fields
            .Where(item => !string.IsNullOrWhiteSpace(item))
            .Select(item => item.Trim())
            .ToArray();
        return cleaned.Length > 0 ? string.Join(separator, cleaned) : null;
    }

    private static string FormatBbox(IReadOnlyList<double> bbox)
    {
        if (bbox.Count is not (4 or 6))
        {
            throw new ArgumentException($"Bbox must have 4 or 6 coordinates; got {bbox.Count}.", nameof(bbox));
        }

        foreach (var value in bbox)
        {
            if (!double.IsFinite(value))
            {
                throw new ArgumentException("Bbox coordinates must be finite numbers.", nameof(bbox));
            }
        }

        return string.Join(",", bbox.Select(coord => coord.ToString(CultureInfo.InvariantCulture)));
    }

    private static void ValidateFeatureCollection(JsonElement element)
    {
        if (element.ValueKind != JsonValueKind.Object ||
            !element.TryGetProperty("type", out var typeProp) ||
            typeProp.GetString() != "FeatureCollection" ||
            !element.TryGetProperty("features", out var featuresProp) ||
            featuresProp.ValueKind != JsonValueKind.Array)
        {
            throw new ArgumentException("Expected a GeoJSON FeatureCollection object with a features array.");
        }
    }

    private static string ExtractResultUri(Dictionary<string, JsonElement> outputs, string? outputId)
    {
        if (!string.IsNullOrWhiteSpace(outputId))
        {
            if (!outputs.TryGetValue(outputId, out var selected))
            {
                throw new InvalidOperationException($"Process results do not contain output '{outputId}'.");
            }

            return ExtractMemberUri(selected)
                ?? throw new InvalidOperationException($"Output '{outputId}' does not contain a referenceable URI or FeatureCollection.");
        }

        if (TryExtractTopLevelFeatureCollection(outputs) is { } topLevelUri)
        {
            return topLevelUri;
        }

        foreach (var member in outputs.Values)
        {
            if (ExtractMemberUri(member) is { } uri)
            {
                return uri;
            }
        }

        throw new InvalidOperationException("Process results do not contain a referenceable output URI or FeatureCollection.");
    }

    private static string? TryExtractTopLevelFeatureCollection(Dictionary<string, JsonElement> outputs)
    {
        if (outputs.TryGetValue("type", out var typeEl) &&
            typeEl.ValueKind == JsonValueKind.String &&
            typeEl.GetString() == "FeatureCollection" &&
            outputs.TryGetValue("features", out var featuresEl) &&
            featuresEl.ValueKind == JsonValueKind.Array)
        {
            var raw = JsonSerializer.Serialize(outputs, ProcessesJsonContext.Default.DictionaryStringJsonElement);
            return EncodeGeoJsonDataUri(raw);
        }

        return null;
    }

    private static string? ExtractMemberUri(JsonElement member)
    {
        if (member.ValueKind == JsonValueKind.String)
        {
            var text = member.GetString();
            return string.IsNullOrWhiteSpace(text) ? null : text.Trim();
        }

        if (member.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        if (TryGetNonEmptyString(member, "href") is { } href)
        {
            return href;
        }

        if (IsFeatureCollectionObject(member))
        {
            return EncodeGeoJsonDataUri(member.GetRawText());
        }

        if (member.TryGetProperty("value", out var wrapped))
        {
            return ExtractMemberUri(wrapped);
        }

        return null;
    }

    private static string? TryGetNonEmptyString(JsonElement obj, string propertyName)
    {
        if (obj.TryGetProperty(propertyName, out var prop) && prop.ValueKind == JsonValueKind.String)
        {
            var text = prop.GetString();
            if (!string.IsNullOrWhiteSpace(text))
            {
                return text.Trim();
            }
        }

        return null;
    }

    private static bool IsFeatureCollectionObject(JsonElement element)
        => element.TryGetProperty("type", out var typeProp) &&
           typeProp.ValueKind == JsonValueKind.String &&
           typeProp.GetString() == "FeatureCollection" &&
           element.TryGetProperty("features", out var featuresProp) &&
           featuresProp.ValueKind == JsonValueKind.Array;
}
