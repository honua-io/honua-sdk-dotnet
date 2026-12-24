// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Buffers;
using System.Globalization;
using System.Text;
using System.Text.Json;
using Honua.Sdk.Geometry;

namespace Honua.Sdk.Processes;

// The coordinate system a GeoJSON feature collection states for itself, in the member the server reads.
internal static class GeoJsonFrame
{
    private const string Member = "honua:spatialReference";

    private readonly record struct Statement(string Text, int? Srid, bool ServerReadsIt);

    internal static bool IsStated(string featureCollection)
    {
        using var document = JsonDocument.Parse(featureCollection);
        return Read(document.RootElement) is not null;
    }

    internal static void EnsureAgrees(string featureCollection, HonuaCrsReference crs)
    {
        using var document = JsonDocument.Parse(featureCollection);
        EnsureAgrees(Read(document.RootElement), crs);
    }

    internal static string State(string featureCollection, HonuaCrsReference? crs)
    {
        using var document = JsonDocument.Parse(featureCollection);
        var own = Read(document.RootElement);
        if (crs is not null)
        {
            EnsureAgrees(own, crs);
        }

        if (own is { ServerReadsIt: true } || (own is null && crs is null))
        {
            return featureCollection;
        }

        var srid = crs is null ? own!.Value.Srid : crs.Srid;
        return srid is { } known
            ? Write(document.RootElement, known)
            : throw WithoutNumericCode(crs?.Code ?? own!.Value.Text);
    }

    internal static ArgumentException WithoutNumericCode(string crs) =>
        new($"The server identifies the coordinate system of a layer by a numeric code, and '{crs}' has none.");

    private static void EnsureAgrees(Statement? own, HonuaCrsReference crs)
    {
        if (own is { } statement && statement.Srid != crs.Srid)
        {
            throw new ArgumentException(
                $"The layer is declared as '{crs.Code}', but its features state '{statement.Text}'.");
        }
    }

    private static Statement? Read(JsonElement collection)
    {
        if (collection.TryGetProperty(Member, out var label) && label.ValueKind == JsonValueKind.Object)
        {
            if ((ReadSrid(label, "srid") ?? ReadSrid(label, "wkid")) is { } labelled)
            {
                return Known(labelled);
            }

            if (label.TryGetProperty("state", out var state) && state.ValueKind == JsonValueKind.String && state.ValueEquals("mixed"))
            {
                return new Statement("more than one coordinate system", null, ServerReadsIt: true);
            }

            return ReadNamedCrs(collection);
        }

        return ReadSrid(collection, "srid") is { } srid ? Known(srid) : ReadNamedCrs(collection);
    }

    private static Statement Known(int srid) => new(
        "EPSG:" + srid.ToString(CultureInfo.InvariantCulture), HonuaCrsReference.FromEpsg(srid).Srid, ServerReadsIt: true);

    private static int? ReadSrid(JsonElement holder, string name) =>
        holder.TryGetProperty(name, out var srid) && srid.ValueKind == JsonValueKind.Number &&
        srid.TryGetInt32(out var value) && value > 0
            ? value
            : null;

    private static Statement? ReadNamedCrs(JsonElement collection)
    {
        if (!collection.TryGetProperty("crs", out var crs) || crs.ValueKind == JsonValueKind.Null)
        {
            return null;
        }

        var name = crs.ValueKind == JsonValueKind.Object &&
            crs.TryGetProperty("properties", out var properties) && properties.ValueKind == JsonValueKind.Object &&
            properties.TryGetProperty("name", out var text) && text.ValueKind == JsonValueKind.String
                ? text.GetString()!
                : crs.GetRawText();
        var srid = HonuaSpatialReference.TryParse(name, out var reference) ? reference?.EpsgOrEsriCode : null;
        return new Statement(name, srid, ServerReadsIt: false);
    }

    private static string Write(JsonElement collection, int srid)
    {
        var buffer = new ArrayBufferWriter<byte>();
        using (var writer = new Utf8JsonWriter(buffer))
        {
            writer.WriteStartObject();
            foreach (var property in collection.EnumerateObject().Where(property => property.Name != Member))
            {
                property.WriteTo(writer);
            }

            writer.WriteStartObject(Member);
            writer.WriteString("schemaVersion", "honua.feature-crs/v1");
            writer.WriteString("state", "known");
            writer.WriteNumber("srid", srid);
            writer.WriteEndObject();
            writer.WriteEndObject();
        }

        return Encoding.UTF8.GetString(buffer.WrittenSpan);
    }
}
