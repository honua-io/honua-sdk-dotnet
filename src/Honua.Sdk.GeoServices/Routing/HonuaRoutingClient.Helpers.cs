// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Buffers;
using System.Globalization;
using System.Text;
using System.Text.Json;
using Honua.Sdk.Abstractions.Routing;
using Microsoft.Extensions.Options;
using Honua.Sdk.Abstractions.Http;

namespace Honua.Sdk.GeoServices.Routing;

public sealed partial class HonuaRoutingClient
{
    private async Task<string> GetStringAsync(string url, CancellationToken cancellationToken)
    {
        using var response = await _http.GetOrFailAsync(CreateRequestUri(url), cancellationToken).ConfigureAwait(false);
        var body = await BoundedHttpContentReader.ReadResponseStringAsync(response, cancellationToken).ConfigureAwait(false);
        GeoServicesHttp.EnsureSuccess(response, body);
        return body;
    }

    private async Task<string> PostFormAsync(
        string path,
        List<(string Key, string? Value)> parameters,
        CancellationToken cancellationToken)
    {
        using var content = new FormUrlEncodedContent(
            parameters
                .Where(parameter => !string.IsNullOrWhiteSpace(parameter.Value))
                .Select(parameter => new KeyValuePair<string, string>(parameter.Key, parameter.Value!)));

        using var response = await _http.PostReadAsync(CreateRequestUri(path), content, cancellationToken).ConfigureAwait(false);
        var body = await BoundedHttpContentReader.ReadResponseStringAsync(response, cancellationToken).ConfigureAwait(false);
        GeoServicesHttp.EnsureSuccess(response, body);
        return body;
    }

    private static HonuaGeoServicesClientOptions GetOptionsValue(IOptions<HonuaGeoServicesClientOptions> options)
    {
        ArgumentNullException.ThrowIfNull(options);
        return options.Value;
    }

    private string BuildNasOperationPath(
        string? serviceId,
        string? layerName,
        string operation,
        string defaultLayerName)
    {
        var resolvedServiceId = ResolveServiceId(serviceId);
        var resolvedLayerName = ResolveLayerName(layerName, defaultLayerName);
        return $"{BuildNasLayerPath(resolvedServiceId, resolvedLayerName)}/{operation}";
    }

    private static string BuildNasLayerPath(string serviceId, string layerName)
        => $"/rest/services/{Honua.Sdk.Abstractions.HonuaPathSegment.Escape(serviceId, nameof(serviceId))}/NAServer/{Honua.Sdk.Abstractions.HonuaPathSegment.Escape(layerName, nameof(layerName))}";

    private string ResolveServiceId(string? serviceId)
    {
        var resolved = string.IsNullOrWhiteSpace(serviceId) ? _options.RoutingServiceId : serviceId;
        return string.IsNullOrWhiteSpace(resolved)
            ? throw new InvalidOperationException("Honua GeoServices routing service id must be configured.")
            : resolved;
    }

    private static string ResolveLayerName(string? layerName, string defaultLayerName)
    {
        var resolved = string.IsNullOrWhiteSpace(layerName) ? defaultLayerName : layerName;
        return string.IsNullOrWhiteSpace(resolved)
            ? throw new InvalidOperationException("Honua GeoServices routing layer name must be configured.")
            : resolved;
    }

    private static void AddPointBarriers(
        List<(string Key, string? Value)> form,
        IReadOnlyList<RoutingLocation>? pointBarriers)
    {
        if (pointBarriers is not { Count: > 0 })
        {
            return;
        }

        ValidateLocations(pointBarriers, minCount: 1, nameof(pointBarriers));
        form.Add(("barriers", SerializeFeatureSet(pointBarriers)));
    }

    private static string SerializeFeatureSet(IReadOnlyList<RoutingLocation> locations)
    {
        var buffer = new ArrayBufferWriter<byte>();
        using (var writer = new Utf8JsonWriter(buffer))
        {
            writer.WriteStartObject();
            writer.WritePropertyName("features");
            writer.WriteStartArray();
            foreach (var location in locations)
            {
                writer.WriteStartObject();
                writer.WritePropertyName("geometry");
                WritePointGeometry(writer, location.Coordinate);

                if (HasAttributes(location))
                {
                    writer.WritePropertyName("attributes");
                    WriteAttributes(writer, location);
                }

                writer.WriteEndObject();
            }

            writer.WriteEndArray();
            writer.WritePropertyName("spatialReference");
            WriteSpatialReference(writer);
            writer.WriteEndObject();
        }

        return Encoding.UTF8.GetString(buffer.WrittenSpan);
    }

    private static void WritePointGeometry(Utf8JsonWriter writer, RoutingCoordinate coordinate)
    {
        writer.WriteStartObject();
        writer.WriteNumber("x", coordinate.Longitude);
        writer.WriteNumber("y", coordinate.Latitude);
        writer.WritePropertyName("spatialReference");
        WriteSpatialReference(writer);
        writer.WriteEndObject();
    }

    private static void WriteSpatialReference(Utf8JsonWriter writer)
    {
        writer.WriteStartObject();
        writer.WriteNumber("wkid", 4326);
        writer.WriteEndObject();
    }

    private static bool HasAttributes(RoutingLocation location)
        => !string.IsNullOrWhiteSpace(location.Id) ||
           !string.IsNullOrWhiteSpace(location.Name) ||
           location.TimeWindow is not null ||
           location.Attributes is { Count: > 0 };

    private static void WriteAttributes(Utf8JsonWriter writer, RoutingLocation location)
    {
        writer.WriteStartObject();
        if (!string.IsNullOrWhiteSpace(location.Id))
        {
            writer.WriteString("Id", location.Id);
        }

        if (!string.IsNullOrWhiteSpace(location.Name))
        {
            writer.WriteString("Name", location.Name);
        }

        if (location.TimeWindow?.Start is { } start)
        {
            writer.WriteString("TimeWindowStart", FormatStartTime(start));
        }

        if (location.TimeWindow?.End is { } end)
        {
            writer.WriteString("TimeWindowEnd", FormatStartTime(end));
        }

        if (location.Attributes is not null)
        {
            foreach (var attribute in location.Attributes)
            {
                writer.WritePropertyName(attribute.Key);
                attribute.Value.WriteTo(writer);
            }
        }

        writer.WriteEndObject();
    }

    private static void ValidateLocations(IReadOnlyList<RoutingLocation> locations, int minCount, string parameterName)
    {
        ArgumentNullException.ThrowIfNull(locations);

        if (locations.Count < minCount)
        {
            throw new ArgumentException($"At least {minCount} routing location(s) are required.", parameterName);
        }

        foreach (var location in locations)
        {
            ArgumentNullException.ThrowIfNull(location);
            if (!double.IsFinite(location.Coordinate.Longitude) || !double.IsFinite(location.Coordinate.Latitude))
            {
                throw new ArgumentOutOfRangeException(parameterName, "Routing coordinates must be finite numbers.");
            }

            if (location.Coordinate.Latitude is < -90 or > 90)
            {
                throw new ArgumentOutOfRangeException(parameterName, "Routing latitude must be between -90 and 90.");
            }

            if (location.Coordinate.Longitude is < -180 or > 180)
            {
                throw new ArgumentOutOfRangeException(parameterName, "Routing longitude must be between -180 and 180.");
            }
        }
    }

    private static void AddAdditionalParameters(
        List<(string Key, string? Value)> form,
        IReadOnlyDictionary<string, string?>? additionalParameters)
    {
        if (additionalParameters is null)
        {
            return;
        }

        foreach (var parameter in additionalParameters)
        {
            form.Add((parameter.Key, parameter.Value));
        }
    }

    private static string? FormatStartTime(DateTimeOffset? startTime)
        => startTime?.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture);

    private static Uri CreateRequestUri(string url) => new(url, UriKind.RelativeOrAbsolute);

    private static List<RouteTravelMode> ParseTravelModes(JsonElement root)
    {
        if (!TryGetProperty(root, "supportedTravelModes", out var travelModes))
        {
            return [];
        }

        if (travelModes.ValueKind == JsonValueKind.String &&
            TryParseJson(travelModes.GetString(), out var parsedModes))
        {
            using (parsedModes)
            {
                return ParseTravelModes(parsedModes.RootElement);
            }
        }

        if (travelModes.ValueKind != JsonValueKind.Array)
        {
            return [];
        }

        var modes = new List<RouteTravelMode>();
        foreach (var mode in travelModes.EnumerateArray())
        {
            modes.Add(new RouteTravelMode
            {
                Name = ReadString(mode, "name", "Name", "id", "Id"),
                Type = ReadString(mode, "type", "Type"),
                Description = ReadString(mode, "description", "Description"),
                Raw = mode.Clone(),
            });
        }

        return modes;
    }

    private static string? ParseDefaultTravelMode(JsonElement root)
    {
        if (!TryGetProperty(root, "defaultTravelMode", out var value))
        {
            return null;
        }

        if (value.ValueKind == JsonValueKind.String)
        {
            return value.GetString();
        }

        if (value.ValueKind == JsonValueKind.Object)
        {
            return ReadString(value, "name", "Name", "id", "Id") ?? value.GetRawText();
        }

        return value.GetRawText();
    }

    private static List<string> ParseDirectionsLanguages(JsonElement root)
    {
        foreach (var propertyName in new[] { "supportedDirectionsLanguages", "directionsLanguages" })
        {
            if (!TryGetProperty(root, propertyName, out var value))
            {
                continue;
            }

            if (value.ValueKind == JsonValueKind.Array)
            {
                return value.EnumerateArray()
                    .Where(item => item.ValueKind == JsonValueKind.String)
                    .Select(item => item.GetString())
                    .OfType<string>()
                    .ToList();
            }

            if (value.ValueKind == JsonValueKind.String)
            {
                return value.GetString()?
                    .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                    .ToList() ?? [];
            }
        }

        return [];
    }

    private static bool TryParseJson(string? json, out JsonDocument document)
    {
        document = default!;
        if (string.IsNullOrWhiteSpace(json))
        {
            return false;
        }

        try
        {
            document = JsonDocument.Parse(json);
            return true;
        }
        catch (JsonException)
        {
            return false;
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
