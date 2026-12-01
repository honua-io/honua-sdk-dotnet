// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Globalization;
using System.Text.Json;
using Honua.Sdk.Abstractions.Routing;

namespace Honua.Sdk.GeoServices.Routing;

public sealed partial class HonuaRoutingClient
{
    /// <summary>Solves an origin-destination cost matrix across origins and destinations using default options.</summary>
    public Task<OriginDestinationCostMatrixResult> SolveOriginDestinationCostMatrixAsync(
        IReadOnlyList<RoutingLocation> origins,
        IReadOnlyList<RoutingLocation> destinations,
        CancellationToken cancellationToken = default)
    {
        return SolveOriginDestinationCostMatrixAsync(
            new OriginDestinationCostMatrixRequest
            {
                Origins = origins,
                Destinations = destinations,
            },
            cancellationToken);
    }

    /// <summary>Solves an origin-destination cost matrix across origins and destinations via NAServer <c>solveODCostMatrix</c>.</summary>
    public async Task<OriginDestinationCostMatrixResult> SolveOriginDestinationCostMatrixAsync(
        OriginDestinationCostMatrixRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(request.Origins);
        ArgumentNullException.ThrowIfNull(request.Destinations);

        ValidateLocations(request.Origins, minCount: 1, nameof(request.Origins));
        ValidateLocations(request.Destinations, minCount: 1, nameof(request.Destinations));

        var options = request.Options ?? new OriginDestinationCostMatrixOptions();
        ValidateOriginDestinationOptions(options);

        var form = BuildOriginDestinationForm(request, options);
        var path = BuildNasOperationPath(
            options.ServiceId,
            options.OriginDestinationLayerName,
            "solveODCostMatrix",
            _options.RoutingOriginDestinationLayerName);

        var body = await PostFormAsync(path, form, cancellationToken).ConfigureAwait(false);
        return RoutingResultParser.ParseOriginDestinationCostMatrix(body);
    }

    private static void ValidateOriginDestinationOptions(OriginDestinationCostMatrixOptions options)
    {
        if (options.DefaultCutoff is { } cutoff && (!double.IsFinite(cutoff) || cutoff <= 0))
        {
            throw new ArgumentOutOfRangeException(
                nameof(options),
                cutoff,
                "DefaultCutoff must be a positive finite number of minutes.");
        }

        if (options.TargetDestinationCount is { } targetCount && targetCount <= 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(options),
                targetCount,
                "TargetDestinationCount must be a positive integer.");
        }

        if (options.OutSpatialReferenceWkid is { } outSr && outSr <= 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(options),
                outSr,
                "OutSpatialReferenceWkid must be a positive SRID.");
        }
    }

    private static List<(string Key, string? Value)> BuildOriginDestinationForm(
        OriginDestinationCostMatrixRequest request,
        OriginDestinationCostMatrixOptions options)
    {
        var form = new List<(string Key, string? Value)>
        {
            ("f", options.ResponseFormat),
            ("origins", SerializeFeatureSet(request.Origins)),
            ("destinations", SerializeFeatureSet(request.Destinations)),
            ("outputType", FormatOriginDestinationOutputType(options.OutputType)),
            ("defaultCutoff", options.DefaultCutoff?.ToString(CultureInfo.InvariantCulture)),
            ("defaultTargetDestinationCount", options.TargetDestinationCount?.ToString(CultureInfo.InvariantCulture)),
            ("outSR", options.OutSpatialReferenceWkid?.ToString(CultureInfo.InvariantCulture)),
            ("travelMode", options.TravelMode),
        };
        AddPointBarriers(form, options.PointBarriers);
        AddAdditionalParameters(form, options.AdditionalParameters);
        return form;
    }

    private static string FormatOriginDestinationOutputType(OriginDestinationOutputType outputType) => outputType switch
    {
        OriginDestinationOutputType.NoLines => "esriNAODOutputNoLines",
        OriginDestinationOutputType.StraightLines => "esriNAODOutputStraightLines",
        _ => throw new ArgumentOutOfRangeException(
            nameof(outputType),
            outputType,
            $"Unsupported origin-destination output type '{outputType}'.")
    };
}

internal static partial class RoutingResultParser
{
    public static OriginDestinationCostMatrixResult ParseOriginDestinationCostMatrix(string body)
    {
        using var document = JsonDocument.Parse(body);
        var root = document.RootElement;
        var entries = new List<OriginDestinationCostEntry>();
        int? wkid = null;

        if (TryGetProperty(root, "odLines", out var odLines) && odLines.ValueKind == JsonValueKind.Object)
        {
            wkid = ReadSpatialReferenceWkid(odLines);
            ParseOdEntries(odLines, entries);
        }

        var messages = ParseOdMessages(root);
        return new OriginDestinationCostMatrixResult
        {
            RawResponse = root.Clone(),
            Entries = entries,
            Messages = messages,
            SpatialReferenceWkid = wkid,
        };
    }

    private static void ParseOdEntries(JsonElement odLines, List<OriginDestinationCostEntry> entries)
    {
        if (!TryGetProperty(odLines, "features", out var features) || features.ValueKind != JsonValueKind.Array)
        {
            return;
        }

        foreach (var feature in features.EnumerateArray())
        {
            if (feature.ValueKind != JsonValueKind.Object ||
                !TryGetProperty(feature, "attributes", out var attributes) ||
                attributes.ValueKind != JsonValueKind.Object)
            {
                continue;
            }

            entries.Add(new OriginDestinationCostEntry
            {
                OriginId = ReadInt(attributes, "OriginID") ?? 0,
                DestinationId = ReadInt(attributes, "DestinationID") ?? 0,
                DestinationRank = ReadInt(attributes, "DestinationRank") ?? 0,
                TotalTime = ReadMinutes(attributes, "Total_Time", "Total_TravelTime"),
                TotalDistance = ReadDouble(attributes, "Total_Distance", "Total_Length"),
                Paths = TryParsePolylinePaths(feature),
            });
        }
    }

    private static List<IReadOnlyList<RoutingCoordinate>>? TryParsePolylinePaths(JsonElement feature)
    {
        if (!TryGetProperty(feature, "geometry", out var geometry) ||
            geometry.ValueKind != JsonValueKind.Object ||
            !TryGetProperty(geometry, "paths", out var pathsElement) ||
            pathsElement.ValueKind != JsonValueKind.Array)
        {
            return null;
        }

        var paths = new List<IReadOnlyList<RoutingCoordinate>>();
        foreach (var pathElement in pathsElement.EnumerateArray())
        {
            var points = ParseCoordinatePath(pathElement);
            if (points.Count > 0)
            {
                paths.Add(points);
            }
        }

        return paths.Count > 0 ? paths : null;
    }

    private static List<RoutingCoordinate> ParseCoordinatePath(JsonElement pathElement)
    {
        var points = new List<RoutingCoordinate>();
        if (pathElement.ValueKind != JsonValueKind.Array)
        {
            return points;
        }

        foreach (var vertex in pathElement.EnumerateArray())
        {
            if (vertex.ValueKind == JsonValueKind.Array &&
                vertex.GetArrayLength() >= 2 &&
                vertex[0].TryGetDouble(out var x) &&
                vertex[1].TryGetDouble(out var y))
            {
                points.Add(new RoutingCoordinate(x, y));
            }
        }

        return points;
    }

    private static List<OriginDestinationCostMatrixMessage> ParseOdMessages(JsonElement root)
    {
        var result = new List<OriginDestinationCostMatrixMessage>();
        if (!TryGetProperty(root, "messages", out var messages) || messages.ValueKind != JsonValueKind.Array)
        {
            return result;
        }

        foreach (var item in messages.EnumerateArray())
        {
            if (item.ValueKind == JsonValueKind.Object)
            {
                result.Add(new OriginDestinationCostMatrixMessage(
                    ReadInt(item, "type"),
                    ReadString(item, "description")));
            }
        }

        return result;
    }

    private static int? ReadSpatialReferenceWkid(JsonElement odLines)
    {
        if (!TryGetProperty(odLines, "spatialReference", out var sr) || sr.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        return ReadInt(sr, "wkid", "latestWkid");
    }

    private static int? ReadInt(JsonElement element, params string[] names)
    {
        foreach (var name in names)
        {
            if (!TryGetProperty(element, name, out var value))
            {
                continue;
            }

            if (value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var number))
            {
                return number;
            }

            if (value.ValueKind == JsonValueKind.String &&
                int.TryParse(value.GetString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out number))
            {
                return number;
            }
        }

        return null;
    }
}
