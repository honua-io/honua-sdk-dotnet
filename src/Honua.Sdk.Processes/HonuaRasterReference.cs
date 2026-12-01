// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Globalization;
using System.Text.Json;

namespace Honua.Sdk.Processes;

/// <summary>Source kind represented by a <see cref="HonuaRasterReference"/>.</summary>
public enum HonuaRasterReferenceKind
{
    /// <summary>Inline base64-encoded GeoTIFF raster payload.</summary>
    InlineBase64 = 0,

    /// <summary>Catalog raster layer identifier resolved server-side at submit time.</summary>
    CatalogLayer = 1,

    /// <summary>Registered raster identifier resolved server-side at submit time.</summary>
    RasterId = 2
}

/// <summary>Typed reference to a raster source for OGC API Processes raster and surface calls.</summary>
public sealed record HonuaRasterReference
{
    private HonuaRasterReference(HonuaRasterReferenceKind kind)
    {
        Kind = kind;
    }

    /// <summary>Source kind of this raster reference.</summary>
    public HonuaRasterReferenceKind Kind { get; }

    /// <summary>Base64-encoded GeoTIFF bytes when <see cref="Kind"/> is <see cref="HonuaRasterReferenceKind.InlineBase64"/>.</summary>
    public string? Base64GeoTiff { get; init; }

    /// <summary>Catalog raster layer identifier when <see cref="Kind"/> is <see cref="HonuaRasterReferenceKind.CatalogLayer"/>.</summary>
    public int? LayerId { get; init; }

    /// <summary>Registered raster identifier when <see cref="Kind"/> is <see cref="HonuaRasterReferenceKind.RasterId"/>.</summary>
    public long? RasterId { get; init; }

    /// <summary>Creates an inline raster reference from a base64-encoded GeoTIFF string.</summary>
    public static HonuaRasterReference FromBase64(string base64GeoTiff)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(base64GeoTiff);
        return new HonuaRasterReference(HonuaRasterReferenceKind.InlineBase64)
        {
            Base64GeoTiff = base64GeoTiff.Trim()
        };
    }

    /// <summary>Creates an inline raster reference by base64-encoding raw GeoTIFF bytes.</summary>
    public static HonuaRasterReference FromBytes(ReadOnlyMemory<byte> geoTiffBytes)
    {
        if (geoTiffBytes.IsEmpty)
        {
            throw new ArgumentException("GeoTIFF byte payload must not be empty.", nameof(geoTiffBytes));
        }

        return new HonuaRasterReference(HonuaRasterReferenceKind.InlineBase64)
        {
            Base64GeoTiff = Convert.ToBase64String(geoTiffBytes.Span)
        };
    }

    /// <summary>Creates a raster reference targeting a catalog raster layer identifier.</summary>
    public static HonuaRasterReference FromCatalogLayer(int layerId)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(layerId);
        return new HonuaRasterReference(HonuaRasterReferenceKind.CatalogLayer)
        {
            LayerId = layerId
        };
    }

    /// <summary>Creates a raster reference targeting a positive registered raster identifier.</summary>
    public static HonuaRasterReference FromRasterId(long rasterId)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(rasterId);
        return new HonuaRasterReference(HonuaRasterReferenceKind.RasterId)
        {
            RasterId = rasterId
        };
    }

    /// <summary>Projects this raster reference onto canonical OGC API Processes wire inputs (<c>source</c>, <c>layerId</c>, or <c>rasterId</c>).</summary>
    public IReadOnlyDictionary<string, JsonElement> ToInputs() => Kind switch
    {
        HonuaRasterReferenceKind.InlineBase64 => new Dictionary<string, JsonElement>(StringComparer.Ordinal)
        {
            ["source"] = HonuaLayerDestination.SerializeString(Base64GeoTiff!)
        },
        HonuaRasterReferenceKind.CatalogLayer => new Dictionary<string, JsonElement>(StringComparer.Ordinal)
        {
            ["layerId"] = HonuaLayerDestination.SerializeString(LayerId!.Value.ToString(CultureInfo.InvariantCulture))
        },
        HonuaRasterReferenceKind.RasterId => new Dictionary<string, JsonElement>(StringComparer.Ordinal)
        {
            ["rasterId"] = HonuaLayerDestination.SerializeString(RasterId!.Value.ToString(CultureInfo.InvariantCulture))
        },
        _ => throw new InvalidOperationException($"Unsupported raster reference kind '{Kind}'.")
    };

    internal string ToInlineBase64(string operationName)
    {
        if (Kind != HonuaRasterReferenceKind.InlineBase64 || string.IsNullOrWhiteSpace(Base64GeoTiff))
        {
            throw new ArgumentException(
                $"{operationName} requires an InlineBase64 raster reference; got '{Kind}'.");
        }

        return Base64GeoTiff;
    }
}
