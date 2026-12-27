// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Globalization;
using System.Text.Json;
using Honua.Sdk.Abstractions.Routing;

namespace Honua.Sdk.GeoServices.Routing;

internal static partial class RoutingResultParser
{
    public static RouteResult ParseRoute(string body)
    {
        using var document = GeoServicesHttp.Json.ReadDocument(body, "routing response");
        var directions = ParseDirections(document.RootElement);
        var routes = ParseRouteSummaries(document.RootElement);
        if (routes.Count == 0)
        {
            routes = ParseDirectionSummaries(document.RootElement);
        }

        return new RouteResult(document.RootElement.Clone(), routes, directions);
    }

    public static ServiceAreaResult ParseServiceArea(string body)
    {
        using var document = GeoServicesHttp.Json.ReadDocument(body, "routing response");
        return new ServiceAreaResult(document.RootElement.Clone());
    }

    public static ClosestFacilityResult ParseClosestFacility(string body)
    {
        using var document = GeoServicesHttp.Json.ReadDocument(body, "routing response");
        var routes = ParseRouteSummaries(document.RootElement);
        if (routes.Count == 0)
        {
            routes = ParseDirectionSummaries(document.RootElement);
        }

        return new ClosestFacilityResult(document.RootElement.Clone(), routes, ParseDirections(document.RootElement));
    }

    private static List<RouteDirectionStep> ParseDirections(JsonElement root)
    {
        var steps = new List<RouteDirectionStep>();
        if (!TryGetProperty(root, "directions", out var directions))
        {
            return steps;
        }

        foreach (var directionSet in EnumerateObjectOrArray(directions))
        {
            if (!TryGetProperty(directionSet, "features", out var features))
            {
                continue;
            }

            foreach (var feature in EnumerateObjectOrArray(features))
            {
                if (!TryGetProperty(feature, "attributes", out var attributes))
                {
                    continue;
                }

                steps.Add(new RouteDirectionStep(
                    ReadString(attributes, "text", "Text", "maneuverText", "driveInstruction"),
                    ReadDouble(attributes, "length", "Length", "distance", "Distance"),
                    ReadMinutes(attributes, "time", "Time", "minutes", "Minutes"),
                    ReadString(attributes, "maneuverType", "ManeuverType", "type")));
            }
        }

        return steps;
    }

    private static List<RouteSummary> ParseRouteSummaries(JsonElement root)
    {
        var summaries = new List<RouteSummary>();
        if (!TryGetProperty(root, "routes", out var routes) || !TryGetProperty(routes, "features", out var features))
        {
            return summaries;
        }

        foreach (var feature in EnumerateObjectOrArray(features))
        {
            if (!TryGetProperty(feature, "attributes", out var attributes))
            {
                continue;
            }

            summaries.Add(new RouteSummary(
                ReadString(attributes, "Name", "name", "RouteName"),
                ReadDouble(attributes, "Total_Length", "Total_Distance", "totalLength", "TotalDistance", "totalDistance"),
                ReadMinutes(attributes, "Total_Time", "totalTime", "Total_TravelTime", "travelTime")));
        }

        return summaries;
    }

    private static List<RouteSummary> ParseDirectionSummaries(JsonElement root)
    {
        var summaries = new List<RouteSummary>();
        if (!TryGetProperty(root, "directions", out var directions))
        {
            return summaries;
        }

        foreach (var directionSet in EnumerateObjectOrArray(directions))
        {
            if (!TryGetProperty(directionSet, "summary", out var summary))
            {
                continue;
            }

            summaries.Add(new RouteSummary(
                ReadString(summary, "routeName", "RouteName", "Name"),
                ReadDouble(summary, "totalLength", "Total_Length", "Total_Distance", "totalDistance"),
                ReadMinutes(summary, "totalTime", "Total_Time", "travelTime")));
        }

        return summaries;
    }

    private static IEnumerable<JsonElement> EnumerateObjectOrArray(JsonElement element)
    {
        if (element.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in element.EnumerateArray())
            {
                yield return item;
            }
        }
        else if (element.ValueKind == JsonValueKind.Object)
        {
            yield return element;
        }
    }

    private static string? ReadString(JsonElement element, params string[] names)
    {
        foreach (var name in names)
        {
            if (TryGetProperty(element, name, out var value) && value.ValueKind == JsonValueKind.String)
            {
                return value.GetString();
            }
        }

        return null;
    }

    private static double? ReadDouble(JsonElement element, params string[] names)
    {
        foreach (var name in names)
        {
            if (!TryGetProperty(element, name, out var value))
            {
                continue;
            }

            if (value.ValueKind == JsonValueKind.Number && value.TryGetDouble(out var number))
            {
                return number;
            }

            if (value.ValueKind == JsonValueKind.String &&
                double.TryParse(value.GetString(), NumberStyles.Float, CultureInfo.InvariantCulture, out number))
            {
                return number;
            }
        }

        return null;
    }

    private static TimeSpan? ReadMinutes(JsonElement element, params string[] names)
    {
        var value = ReadDouble(element, names);
        if (value is not { } minutes
            || !double.IsFinite(minutes)
            || minutes < TimeSpan.MinValue.TotalMinutes
            || minutes > TimeSpan.MaxValue.TotalMinutes)
        {
            return null;
        }

        return TimeSpan.FromMinutes(minutes);
    }

    private static bool TryGetProperty(JsonElement element, string name, out JsonElement value)
    {
        if (element.ValueKind == JsonValueKind.Object)
        {
            foreach (var property in element.EnumerateObject())
            {
                if (string.Equals(property.Name, name, StringComparison.OrdinalIgnoreCase))
                {
                    value = property.Value;
                    return true;
                }
            }
        }

        value = default;
        return false;
    }
}
