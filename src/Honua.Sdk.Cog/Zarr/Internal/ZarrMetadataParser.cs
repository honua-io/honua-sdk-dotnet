// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Globalization;
using System.IO.Compression;
using System.Text.Json;

namespace Honua.Sdk.Cog.Zarr.Internal;

internal static class ZarrMetadataParser
{
    internal static ZarrArrayMetadata ParseV3(JsonElement root)
    {
        if (root.ValueKind != JsonValueKind.Object)
        {
            throw new InvalidDataException("Zarr v3 metadata document must be a JSON object.");
        }

        var nodeTypeRaw = ReadString(root, "node_type") ?? "array";
        var nodeType = string.Equals(nodeTypeRaw, "group", StringComparison.OrdinalIgnoreCase)
            ? ZarrNodeType.Group
            : ZarrNodeType.Array;

        var (separator, prefix) = ParseV3ChunkKeyEncoding(root);
        var (codecs, compressor) = ParseV3Codecs(root);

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
            DimensionNames = ReadStringArray(root, "dimension_names"),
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
        var codecs = compressor is null ? Array.Empty<string>() : new[] { compressor };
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

    internal static (byte[] Payload, bool Decompressed) TryDecompressChunk(
        byte[] raw,
        string? compressor,
        int maxBytes)
    {
        if (string.IsNullOrWhiteSpace(compressor))
        {
            return (raw, false);
        }

        if (string.Equals(compressor, "gzip", StringComparison.OrdinalIgnoreCase))
        {
            return (DecompressStream(raw, maxBytes, static s => new GZipStream(s, CompressionMode.Decompress)), true);
        }

        if (string.Equals(compressor, "zlib", StringComparison.OrdinalIgnoreCase))
        {
            return (DecompressStream(raw, maxBytes, static s => new ZLibStream(s, CompressionMode.Decompress)), true);
        }

        return (raw, false);
    }

    private static (string Separator, string Prefix) ParseV3ChunkKeyEncoding(JsonElement root)
    {
        if (!root.TryGetProperty("chunk_key_encoding", out var encoding) || encoding.ValueKind != JsonValueKind.Object)
        {
            return ("/", "c");
        }

        var name = ReadString(encoding, "name") ?? "default";
        var configSeparator = encoding.TryGetProperty("configuration", out var cfg) && cfg.ValueKind == JsonValueKind.Object
            ? ReadString(cfg, "separator")
            : null;

        if (string.Equals(name, "v2", StringComparison.OrdinalIgnoreCase))
        {
            return (configSeparator ?? ".", string.Empty);
        }

        return (configSeparator ?? "/", "c");
    }

    private static (string[] Codecs, string? Compressor) ParseV3Codecs(JsonElement root)
    {
        if (!root.TryGetProperty("codecs", out var codecsElement) || codecsElement.ValueKind != JsonValueKind.Array)
        {
            return ([], null);
        }

        var names = new List<string>();
        string? compressor = null;
        foreach (var item in codecsElement.EnumerateArray())
        {
            var name = ReadString(item, "name");
            if (string.IsNullOrWhiteSpace(name))
            {
                continue;
            }

            names.Add(name);
            if (!string.Equals(name, "bytes", StringComparison.OrdinalIgnoreCase)
                && !string.Equals(name, "transpose", StringComparison.OrdinalIgnoreCase))
            {
                compressor = name;
            }
        }

        return ([.. names], compressor);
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
    {
        if (!root.TryGetProperty("compressor", out var comp) || comp.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        return ReadString(comp, "id");
    }

    private static long[] ReadInt64Array(JsonElement root, string name)
    {
        if (!root.TryGetProperty(name, out var element) || element.ValueKind != JsonValueKind.Array)
        {
            return [];
        }

        var values = new List<long>();
        foreach (var item in element.EnumerateArray())
        {
            if (item.ValueKind == JsonValueKind.Number && item.TryGetInt64(out var parsed))
            {
                values.Add(parsed);
            }
        }

        return [.. values];
    }

    private static int[] ReadInt32Array(JsonElement root, string name)
    {
        if (!root.TryGetProperty(name, out var element) || element.ValueKind != JsonValueKind.Array)
        {
            return [];
        }

        var values = new List<int>();
        foreach (var item in element.EnumerateArray())
        {
            if (item.ValueKind == JsonValueKind.Number && item.TryGetInt32(out var parsed))
            {
                values.Add(parsed);
            }
        }

        return [.. values];
    }

    private static string[] ReadStringArray(JsonElement root, string name)
    {
        if (!root.TryGetProperty(name, out var element) || element.ValueKind != JsonValueKind.Array)
        {
            return [];
        }

        var values = new List<string>();
        foreach (var item in element.EnumerateArray())
        {
            if (item.ValueKind == JsonValueKind.String && item.GetString() is { } text)
            {
                values.Add(text);
            }
        }

        return [.. values];
    }

    private static string? ReadString(JsonElement root, string name)
        => root.TryGetProperty(name, out var element) && element.ValueKind == JsonValueKind.String
            ? element.GetString()
            : null;

    private static JsonElement? TryCloneProperty(JsonElement root, string name)
        => root.TryGetProperty(name, out var element) ? element.Clone() : null;

    private static byte[] DecompressStream(byte[] data, int maxBytes, Func<Stream, Stream> createStream)
    {
        using var input = new MemoryStream(data, writable: false);
        using var codec = createStream(input);
        using var output = new MemoryStream();
        var buffer = new byte[8192];
        var total = 0;
        int read;
        while ((read = codec.Read(buffer, 0, buffer.Length)) > 0)
        {
            if (read > maxBytes - total)
            {
                throw new InvalidDataException($"Decompressed Zarr chunk exceeds maximum allowed size of {maxBytes} bytes.");
            }

            total += read;
            output.Write(buffer, 0, read);
        }

        return output.ToArray();
    }
}
