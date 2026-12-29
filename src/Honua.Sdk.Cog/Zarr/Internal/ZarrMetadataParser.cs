// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Globalization;
using System.Text.Json;

namespace Honua.Sdk.Cog.Zarr.Internal;

internal static class ZarrMetadataParser
{
    private const int MaxDimensions = 64;

    internal static ZarrArrayMetadata ParseV3(JsonElement root)
    {
        if (root.ValueKind != JsonValueKind.Object)
        {
            throw new InvalidDataException("Zarr v3 metadata document must be a JSON object.");
        }

        if (root.TryGetProperty("storage_transformers", out var transformers)
            && transformers.ValueKind == JsonValueKind.Array
            && transformers.GetArrayLength() > 0)
        {
            throw new NotSupportedException($"The Zarr storage transformer '{ReadExtensionName(transformers[0], "name")}' is not supported.");
        }

        var nodeTypeRaw = ReadString(root, "node_type") ?? "array";
        var nodeType = string.Equals(nodeTypeRaw, "group", StringComparison.OrdinalIgnoreCase)
            ? ZarrNodeType.Group
            : ZarrNodeType.Array;

        var (separator, prefix) = ParseV3ChunkKeyEncoding(root);
        var (codecs, compressor) = nodeType == ZarrNodeType.Array ? ParseV3Codecs(root) : ([], null);

        return new ZarrArrayMetadata
        {
            Format = ZarrFormatVersion.V3,
            NodeType = nodeType,
            Shape = ReadInt64Array(root, "shape"),
            Chunks = ReadV3ChunkShape(root),
            DataType = ReadString(root, "data_type"),
            DimensionSeparator = separator,
            ChunkKeyPrefix = prefix,
            Compressor = compressor,
            Codecs = codecs,
            FillValue = TryCloneProperty(root, "fill_value"),
            DimensionNames = ReadDimensionNames(root),
            Attributes = TryCloneProperty(root, "attributes"),
            RawMetadata = root.Clone(),
        };
    }

    internal static ZarrArrayMetadata ParseV2Array(JsonElement root)
    {
        if (root.ValueKind != JsonValueKind.Object)
        {
            throw new InvalidDataException("Zarr v2 .zarray document must be a JSON object.");
        }

        var compressor = ReadV2Compressor(root);
        string[] codecs = compressor is null ? ReadV2Filters(root) : [.. ReadV2Filters(root), compressor];
        var separator = ReadString(root, "dimension_separator") ?? ".";

        return new ZarrArrayMetadata
        {
            Format = ZarrFormatVersion.V2,
            NodeType = ZarrNodeType.Array,
            Shape = ReadInt64Array(root, "shape"),
            Chunks = ReadInt32Array(root, "chunks"),
            DataType = ReadString(root, "dtype"),
            Order = ReadString(root, "order"),
            DimensionSeparator = separator,
            ChunkKeyPrefix = string.Empty,
            Compressor = compressor,
            Codecs = codecs,
            FillValue = TryCloneProperty(root, "fill_value"),
            RawMetadata = root.Clone(),
        };
    }

    internal static ZarrArrayMetadata ParseV2Group(JsonElement root) => new()
    {
        Format = ZarrFormatVersion.V2,
        NodeType = ZarrNodeType.Group,
        RawMetadata = root.Clone(),
    };

    internal static string FormatChunkKey(ZarrArrayMetadata metadata, IReadOnlyList<int> coordinates)
    {
        ArgumentNullException.ThrowIfNull(metadata);
        ArgumentNullException.ThrowIfNull(coordinates);

        if (metadata.NodeType != ZarrNodeType.Array)
        {
            throw new InvalidOperationException("Cannot read chunks from a Zarr group node.");
        }

        if (metadata.Shape.Count > 0 && coordinates.Count != metadata.Shape.Count)
        {
            throw new ArgumentException(
                $"The Zarr array has {metadata.Shape.Count} dimensions, but the chunk coordinate has {coordinates.Count}.", nameof(coordinates));
        }

        for (var i = 0; i < coordinates.Count; i++)
        {
            if (coordinates[i] < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(coordinates), "Zarr chunk coordinates must be non-negative.");
            }
        }

        var separator = string.IsNullOrEmpty(metadata.DimensionSeparator) ? "." : metadata.DimensionSeparator;
        if (coordinates.Count == 0)
        {
            return string.IsNullOrEmpty(metadata.ChunkKeyPrefix) ? "0" : metadata.ChunkKeyPrefix;
        }

        var joined = string.Join(separator, coordinates.Select(static c => c.ToString(CultureInfo.InvariantCulture)));
        return string.IsNullOrEmpty(metadata.ChunkKeyPrefix)
            ? joined
            : $"{metadata.ChunkKeyPrefix}{separator}{joined}";
    }

    private static (string Separator, string Prefix) ParseV3ChunkKeyEncoding(JsonElement root)
    {
        if (!root.TryGetProperty("chunk_key_encoding", out var encoding))
        {
            return ("/", "c");
        }

        var name = ReadExtensionName(encoding, "name");
        var configSeparator = encoding.ValueKind == JsonValueKind.Object && encoding.TryGetProperty("configuration", out var cfg) && cfg.ValueKind == JsonValueKind.Object
            ? ReadString(cfg, "separator")
            : null;

        if (string.Equals(name, "v2", StringComparison.OrdinalIgnoreCase))
        {
            return (configSeparator ?? ".", string.Empty);
        }

        return string.Equals(name, "default", StringComparison.OrdinalIgnoreCase)
            ? (configSeparator ?? "/", "c")
            : throw new NotSupportedException($"The Zarr chunk key encoding '{name}' is not supported.");
    }

    private static (string[] Codecs, string? Compressor) ParseV3Codecs(JsonElement root)
    {
        string[] names = root.TryGetProperty("codecs", out var codecs) && codecs.ValueKind == JsonValueKind.Array && codecs.GetArrayLength() > 0
            ? [.. codecs.EnumerateArray().Select(static codec => ReadExtensionName(codec, "name"))]
            : throw new InvalidDataException("A Zarr v3 array must list at least one codec.");
        return (names, names.LastOrDefault(static name => name is not ("bytes" or "transpose" or "crc32c")));
    }

    // An extension without a configuration may be written as its name alone.
    private static string ReadExtensionName(JsonElement extension, string property)
    {
        var name = extension.ValueKind switch
        {
            JsonValueKind.String => extension.GetString(),
            JsonValueKind.Object => ReadString(extension, property),
            _ => null,
        };
        return string.IsNullOrWhiteSpace(name)
            ? throw new InvalidDataException($"The Zarr metadata has a codec or a chunk key encoding without a '{property}'.")
            : name;
    }

    private static int[] ReadV3ChunkShape(JsonElement root)
    {
        if (!root.TryGetProperty("chunk_grid", out var grid) || grid.ValueKind != JsonValueKind.Object)
        {
            return [];
        }

        if (!grid.TryGetProperty("configuration", out var cfg) || cfg.ValueKind != JsonValueKind.Object)
        {
            return [];
        }

        return ReadInt32Array(cfg, "chunk_shape");
    }

    private static string? ReadV2Compressor(JsonElement root)
        => root.TryGetProperty("compressor", out var compressor) && compressor.ValueKind != JsonValueKind.Null
            ? ReadExtensionName(compressor, "id")
            : null;

    private static string[] ReadV2Filters(JsonElement root)
    {
        if (!root.TryGetProperty("filters", out var filters) || filters.ValueKind == JsonValueKind.Null)
        {
            return [];
        }

        return filters.ValueKind == JsonValueKind.Array
            ? [.. filters.EnumerateArray().Select(static filter => ReadExtensionName(filter, "id"))]
            : throw new InvalidDataException("Zarr v2 'filters' must be a JSON array or null.");
    }

    private static long[] ReadInt64Array(JsonElement root, string name)
    {
        if (TryGetDimensionArray(root, name) is not { } element)
        {
            return [];
        }

        var values = new long[element.GetArrayLength()];
        var index = 0;
        foreach (var item in element.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.Number || !item.TryGetInt64(out var parsed) || parsed < 0)
            {
                throw new InvalidDataException($"Zarr metadata property '{name}' must contain only non-negative 64-bit integers.");
            }

            values[index++] = parsed;
        }

        return values;
    }

    private static int[] ReadInt32Array(JsonElement root, string name)
    {
        if (TryGetDimensionArray(root, name) is not { } element)
        {
            return [];
        }

        var values = new int[element.GetArrayLength()];
        var index = 0;
        foreach (var item in element.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.Number || !item.TryGetInt32(out var parsed) || parsed <= 0)
            {
                throw new InvalidDataException($"Zarr metadata property '{name}' must contain only positive 32-bit integers.");
            }

            values[index++] = parsed;
        }

        return values;
    }

    private static JsonElement? TryGetDimensionArray(JsonElement root, string name)
    {
        if (!root.TryGetProperty(name, out var element))
        {
            return null;
        }

        if (element.ValueKind != JsonValueKind.Array)
        {
            throw new InvalidDataException($"Zarr metadata property '{name}' must be a JSON array.");
        }

        if (element.GetArrayLength() > MaxDimensions)
        {
            throw new InvalidDataException($"Zarr metadata property '{name}' exceeds the maximum supported rank of {MaxDimensions}.");
        }

        return element;
    }

    private static string?[] ReadDimensionNames(JsonElement root)
        => root.TryGetProperty("dimension_names", out var names) && names.ValueKind == JsonValueKind.Array
            ? [.. names.EnumerateArray().Select(name => name.ValueKind == JsonValueKind.String ? name.GetString() : null)]
            : [];

    private static string? ReadString(JsonElement root, string name)
        => root.TryGetProperty(name, out var element) && element.ValueKind == JsonValueKind.String
            ? element.GetString()
            : null;

    private static JsonElement? TryCloneProperty(JsonElement root, string name)
        => root.TryGetProperty(name, out var element) ? element.Clone() : null;
}
