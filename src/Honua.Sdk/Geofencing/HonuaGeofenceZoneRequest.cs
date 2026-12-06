// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Text.Json;
using Honua.Sdk.Admin.Models;
using Honua.Sdk.Geometry;
using NetTopologySuite.Geometries;
using NtsGeometry = NetTopologySuite.Geometries.Geometry;

namespace Honua.Sdk.Geofencing;

/// <summary>Ergonomic alert zone request accepting NetTopologySuite polygons or GeoJSON geometries.</summary>
public sealed record HonuaGeofenceZoneRequest
{
    private const int DefaultSrid = 4326;

    /// <summary>Service identifier owning the geofence zone.</summary>
    public required string ServiceId { get; init; }

    /// <summary>Human-readable zone name.</summary>
    public required string ZoneName { get; init; }

    /// <summary>Optional NetTopologySuite <see cref="Polygon"/> or <see cref="MultiPolygon"/> boundary geometry.</summary>
    public NtsGeometry? Geometry { get; init; }

    /// <summary>Optional GeoJSON polygon or multipolygon string used when <see cref="Geometry"/> is not supplied.</summary>
    public string? GeoJson { get; init; }

    /// <summary>Optional GeoJSON geometry element used when <see cref="Geometry"/> and <see cref="GeoJson"/> are not supplied.</summary>
    public JsonElement? GeoJsonElement { get; init; }

    /// <summary>Optional spatial reference identifier, defaulting to the geometry SRID or EPSG:4326.</summary>
    public int? Srid { get; init; }

    /// <summary>Optional non-secret metadata stored with the server alert zone.</summary>
    public IReadOnlyDictionary<string, string?>? Metadata { get; init; }

    /// <summary>Whether the server alert zone is active.</summary>
    public bool IsActive { get; init; } = true;

    /// <summary>Creates a geofence zone request from a NetTopologySuite <see cref="Polygon"/> or <see cref="MultiPolygon"/>.</summary>
    public static HonuaGeofenceZoneRequest FromGeometry(string serviceId, string zoneName, NtsGeometry geometry)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(serviceId);
        ArgumentException.ThrowIfNullOrWhiteSpace(zoneName);
        ArgumentNullException.ThrowIfNull(geometry);
        return new HonuaGeofenceZoneRequest
        {
            ServiceId = serviceId,
            ZoneName = zoneName,
            Geometry = geometry,
        };
    }

    /// <summary>Creates a geofence zone request from a GeoJSON polygon or multipolygon string.</summary>
    public static HonuaGeofenceZoneRequest FromGeoJson(string serviceId, string zoneName, string geoJson)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(serviceId);
        ArgumentException.ThrowIfNullOrWhiteSpace(zoneName);
        ArgumentException.ThrowIfNullOrWhiteSpace(geoJson);
        return new HonuaGeofenceZoneRequest
        {
            ServiceId = serviceId,
            ZoneName = zoneName,
            GeoJson = geoJson,
        };
    }

    /// <summary>Serializes this request into the server wire <see cref="AlertZoneRequest"/> with WKT geometry.</summary>
    public AlertZoneRequest ToAlertZoneRequest()
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(ServiceId);
        ArgumentException.ThrowIfNullOrWhiteSpace(ZoneName);

        var resolved = ResolvePolygonalGeometry();
        var srid = Srid ?? (resolved.SRID > 0 ? resolved.SRID : DefaultSrid);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(srid);

        return new AlertZoneRequest
        {
            ServiceId = ServiceId.Trim(),
            ZoneName = ZoneName.Trim(),
            Wkt = GeometryText.WriteWkt(resolved),
            Srid = srid,
            Metadata = Metadata is null ? null : new Dictionary<string, string?>(Metadata, StringComparer.Ordinal),
            IsActive = IsActive,
        };
    }

    private NtsGeometry ResolvePolygonalGeometry()
    {
        var geometry = ReadSourceGeometry();
        if (geometry.IsEmpty)
        {
            throw new ArgumentException("Geofence zone geometry must not be empty.");
        }

        if (geometry is not Polygon and not MultiPolygon)
        {
            throw new ArgumentException(
                $"Geofence zones require a Polygon or MultiPolygon geometry, but received '{geometry.GeometryType}'.");
        }

        return geometry;
    }

    private NtsGeometry ReadSourceGeometry()
    {
        var count = (Geometry is not null ? 1 : 0)
            + (!string.IsNullOrWhiteSpace(GeoJson) ? 1 : 0)
            + (GeoJsonElement is { ValueKind: not JsonValueKind.Undefined and not JsonValueKind.Null } ? 1 : 0);
        if (count != 1)
        {
            throw new ArgumentException("Specify exactly one of Geometry, GeoJson, or GeoJsonElement.");
        }

        if (Geometry is not null)
        {
            return Geometry;
        }

        return !string.IsNullOrWhiteSpace(GeoJson)
            ? GeoJsonGeometryConverter.ReadGeometry(GeoJson)
            : GeoJsonGeometryConverter.ReadGeometry(GeoJsonElement!.Value);
    }
}
