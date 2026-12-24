// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Globalization;
using System.Text;
using System.Text.Json;
using Honua.Sdk.Abstractions.Features;
using Honua.Sdk.Processes.Models;

namespace Honua.Sdk.Processes;

public sealed partial record HonuaLayerReference
{
    private const string EmptyFeatureCollection = """{"type":"FeatureCollection","features":[]}""";
    private const string GeoJsonDataUriPrefix = "data:application/geo+json;base64,";
    private const string EveryLocation = "-180,-90,180,90";

    /// <summary>Projects this layer onto the inputs shared by the layer processes; a setting none of them declares is refused.</summary>
    public IReadOnlyDictionary<string, JsonElement> ToInputs()
        => ToInputs(Kind == HonuaLayerReferenceKind.ArtifactRef ? DeclaredInputs.ForKey(InputKey) : DeclaredInputs.AnyLayer);

    /// <summary>Projects this layer onto the inputs declared by <paramref name="process"/>; a setting it does not declare is refused.</summary>
    public IReadOnlyDictionary<string, JsonElement> ToInputs(HonuaProcessDescription process)
    {
        ArgumentNullException.ThrowIfNull(process);
        return ToInputs(DeclaredInputs.Of(process));
    }

    internal string WireKey => Kind switch
    {
        HonuaLayerReferenceKind.CatalogLayer => "layerId",
        HonuaLayerReferenceKind.QueryResult => "queryResultId",
        HonuaLayerReferenceKind.ArtifactRef => InputKey,
        _ => "input"
    };

    internal bool SelectsNoRows => Selection?.ObjectIds is { Count: 0 };

    internal bool HoldsItsOwnFeatures => Kind is HonuaLayerReferenceKind.InlineGeoJson or HonuaLayerReferenceKind.ArtifactRef;

    private bool HasSelection => !string.IsNullOrWhiteSpace(Where) ||
        !string.IsNullOrWhiteSpace(Selection?.Where) ||
        Selection?.ObjectIds is not null ||
        Selection?.Bbox is { Count: > 0 } ||
        Selection?.OutFields is { Count: > 0 };

    internal Dictionary<string, JsonElement> ToInputs(DeclaredInputs process)
    {
        var inputs = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
        if (HoldsItsOwnFeatures)
        {
            AddOwnFeatures(inputs, process);
        }
        else
        {
            AddStoredLayer(inputs, process);
        }

        if (OutputCrs is not null)
        {
            process.Require("outSrid", "an output coordinate system");
            inputs["outSrid"] = HonuaLayerDestination.SerializeString(OutputCrs.ToSridString());
        }

        return inputs;
    }

    private void AddOwnFeatures(Dictionary<string, JsonElement> inputs, DeclaredInputs process)
    {
        var key = WireKey;
        process.Require(key, $"an {Kind} layer");
        if (Crs is null || !process.Contains("sourceCrs"))
        {
            inputs[key] = (this with { OutputCrs = null }).ToFeatureInput(process.ProcessId);
            return;
        }

        inputs[key] = (this with { Crs = null, OutputCrs = null }).ToFeatureInput(process.ProcessId);
        inputs["sourceCrs"] = SourceCrsOf(Crs);
        if (FeaturesInHand(process.ProcessId) is { } features)
        {
            GeoJsonFrame.EnsureAgrees(features, Crs);
        }
    }

    private void AddStoredLayer(Dictionary<string, JsonElement> inputs, DeclaredInputs process)
    {
        var key = WireKey;
        var value = Kind == HonuaLayerReferenceKind.CatalogLayer
            ? LayerId!.Value.ToString(CultureInfo.InvariantCulture)
            : QueryResultId!;
        process.Require(key, $"a {Kind} layer");
        inputs[key] = HonuaLayerDestination.SerializeString(value);
        AddRowFilters(inputs, process);
        if (FormatFieldList(Selection?.OutFields) is { } fields)
        {
            process.Require("outFields", "a choice of output fields");
            inputs["outFields"] = HonuaLayerDestination.SerializeString(fields);
        }

        if (Crs is not null)
        {
            process.Require("sourceCrs", "a source coordinate system for a stored layer, which carries its own");
            inputs["sourceCrs"] = SourceCrsOf(Crs);
        }
    }

    // The server reads this input as an EPSG code or a bare number, whichever authority defined the number.
    private static JsonElement SourceCrsOf(HonuaCrsReference crs) => HonuaLayerDestination.SerializeString(
        crs.Srid is null
            ? throw GeoJsonFrame.WithoutNumericCode(crs.Code)
            : crs.Code.StartsWith("EPSG:", StringComparison.Ordinal) ? crs.Code : crs.ToSridString());

    internal JsonElement ToFeatureInput(string operationName)
    {
        EnsureNoOutputCrs(operationName);
        if (FeaturesInHand(operationName) is { } features)
        {
            var framed = GeoJsonFrame.State(features, Crs);
            return HonuaLayerDestination.SerializeString(EncodeGeoJsonDataUri(framed));
        }

        if (Crs is not null)
        {
            throw new NotSupportedException(
                $"{operationName} has no input for the coordinate system '{Crs.Code}' of a referenced layer. " +
                "The server reads it from the referenced features; pass the features inline to state it here.");
        }

        return IsWebAddress(ArtifactReference!)
            ? ProcessJson.Object(("href", ArtifactReference!), ("type", GeoJsonMediaType))
            : HonuaLayerDestination.SerializeString(ArtifactReference!);
    }

    internal string ToFeatures(string operationName)
    {
        EnsureNoOutputCrs(operationName);
        return FeaturesInHand(operationName) is { } features ? GeoJsonFrame.State(features, Crs) : throw UnsupportedKind(operationName);
    }

    private void EnsureNoOutputCrs(string operationName)
    {
        if (OutputCrs is not null)
        {
            throw new NotSupportedException($"{operationName} has no input for the output coordinate system '{OutputCrs.Code}' of this layer.");
        }
    }

    private string? FeaturesInHand(string operationName) => Kind switch
    {
        _ when !HoldsItsOwnFeatures => throw UnsupportedKind(operationName),
        _ when SelectsNoRows => EmptyFeatureCollection,
        _ when HasSelection => throw new ArgumentException(
            $"{operationName} reads every row and field of an InlineGeoJson or ArtifactRef layer reference. " +
            "Select rows or fields of a catalog layer, or pass only the features to process."),
        HonuaLayerReferenceKind.InlineGeoJson => InlineGeoJson,
        _ => DecodeGeoJsonDataUri(ArtifactReference!)
    };

    private ArgumentException UnsupportedKind(string operationName) =>
        new($"{operationName} requires an InlineGeoJson or ArtifactRef layer reference; got '{Kind}'.");

    internal HonuaLayerReference WithFallbackCrs(HonuaCrsReference? crs) =>
        crs is not null && DecodeGeoJsonDataUri(ArtifactReference ?? string.Empty) is { } features && !GeoJsonFrame.IsStated(features)
            ? this with { Crs = crs }
            : this;

    internal static string EncodeGeoJsonDataUri(string rawGeoJson)
        => GeoJsonDataUriPrefix + Convert.ToBase64String(Encoding.UTF8.GetBytes(rawGeoJson));

    private static string? DecodeGeoJsonDataUri(string uri)
    {
        if (!uri.StartsWith(GeoJsonDataUriPrefix, StringComparison.Ordinal))
        {
            return null;
        }

        try
        {
            return Encoding.UTF8.GetString(Convert.FromBase64String(uri[GeoJsonDataUriPrefix.Length..]));
        }
        catch (FormatException error)
        {
            throw new ArgumentException("The GeoJSON data URI of the layer reference is not valid base64.", error);
        }
    }

    private void AddRowFilters(Dictionary<string, JsonElement> inputs, DeclaredInputs process)
    {
        var where = SelectsNoRows ? EmptySelection.SqlWhere : SqlFilter.And(Where, Selection?.Where);
        if (where is not null)
        {
            process.Require("where", "a row filter");
            inputs["where"] = HonuaLayerDestination.SerializeString(where);
        }

        if (Selection?.ObjectIds is { Count: > 0 } objectIds)
        {
            process.Require("objectIds", "a choice of object IDs");
            inputs["objectIds"] = HonuaLayerDestination.SerializeString(
                string.Join(",", objectIds.Select(id => id.ToString(CultureInfo.InvariantCulture))));
        }

        if (Selection?.Bbox is { Count: > 0 } bbox)
        {
            AddEnvelope(inputs, process, FormatBbox(bbox));
        }
        else if (SelectsNoRows && process.Contains("geometry"))
        {
            // The server parses a constant filter such as 1=0 only next to a spatial filter.
            AddEnvelope(inputs, process, EveryLocation);
        }
    }

    private static void AddEnvelope(Dictionary<string, JsonElement> inputs, DeclaredInputs process, string envelope)
    {
        if (process.Contains("bbox") && !process.Contains("geometryType"))
        {
            inputs["bbox"] = HonuaLayerDestination.SerializeString(envelope);
            return;
        }

        process.Require("geometryType", "a bounding box filter");
        inputs["geometry"] = HonuaLayerDestination.SerializeString(envelope);
        inputs["geometryType"] = HonuaLayerDestination.SerializeString("esriGeometryEnvelope");
        inputs["inSR"] = HonuaLayerDestination.SerializeString("4326");
        inputs["spatialRel"] = HonuaLayerDestination.SerializeString("esriSpatialRelIntersects");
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
        if (bbox.Count != 4)
        {
            throw new ArgumentException($"Bbox must have 4 coordinates (west, south, east, north); got {bbox.Count}.", nameof(bbox));
        }

        if (!bbox.All(double.IsFinite))
        {
            throw new ArgumentException("Bbox coordinates must be finite numbers.", nameof(bbox));
        }

        return string.Join(",", bbox.Select(coord => coord.ToString(CultureInfo.InvariantCulture)));
    }
}
