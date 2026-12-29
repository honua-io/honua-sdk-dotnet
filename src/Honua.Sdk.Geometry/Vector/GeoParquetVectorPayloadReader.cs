// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Text.Json;
using Honua.Sdk.Abstractions.Http;
using Honua.Sdk.Geometry.Vector.Internal;
using NetTopologySuite;
using NetTopologySuite.IO;
using NtsGeometry = NetTopologySuite.Geometries.Geometry;

namespace Honua.Sdk.Geometry.Vector;

/// <summary>Pure .NET, AOT-safe GeoParquet metadata inspector and feature reader.</summary>
public sealed class GeoParquetVectorPayloadReader : IVectorPayloadReader
{
    internal const long DefaultMaxPayloadBytes = BoundedHttpContentReader.DefaultMaxResponseBytes;

    private const int UnknownSrid = 0;

    // A page is larger than its compressed form, so a small payload limit does not lower the limit of a page.
    private const long MinPageLimit = 64L * 1024 * 1024;

    /// <summary>Shared singleton reader instance.</summary>
    public static GeoParquetVectorPayloadReader Instance { get; } = new();

    /// <summary>Payload format handled by this reader.</summary>
    public VectorPayloadFormat Format => VectorPayloadFormat.GeoParquet;

    /// <summary>Reads Parquet footer schema and GeoParquet <c>geo</c> metadata without decompressing row-group data pages.</summary>
    public static Task<GeoParquetFileMetadata> ReadMetadataAsync(
        Stream stream,
        CancellationToken cancellationToken = default)
        => ReadMetadataAsync(stream, new VectorPayloadReadOptions(), cancellationToken);

    /// <summary>Reads the footer schema and <c>geo</c> metadata of a payload up to <see cref="VectorPayloadReadOptions.MaxPayloadBytes"/> (reads only the footer when <paramref name="stream"/> is seekable).</summary>
    public static async Task<GeoParquetFileMetadata> ReadMetadataAsync(
        Stream stream,
        VectorPayloadReadOptions options,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(stream);
        ArgumentNullException.ThrowIfNull(options);
        if (stream.CanSeek)
        {
            return await ReadSeekableMetadataAsync(stream, options.MaxPayloadBytes, cancellationToken).ConfigureAwait(false);
        }

        var bytes = await ReadAllBoundedAsync(stream, options.MaxPayloadBytes, cancellationToken).ConfigureAwait(false);
        return ParquetThriftFooterParser.ParseFooter(bytes).Metadata;
    }

    private static async Task<GeoParquetFileMetadata> ReadSeekableMetadataAsync(
        Stream stream,
        long maxPayloadBytes,
        CancellationToken cancellationToken)
    {
        var maxBytes = BoundedHttpContentReader.InMemory(maxPayloadBytes);
        var length = stream.Length;
        if (length < 12)
        {
            throw new InvalidDataException("Payload is not a valid Parquet file (missing PAR1 header/footer magic).");
        }

        var header = new byte[4];
        stream.Seek(0, SeekOrigin.Begin);
        await stream.ReadExactlyAsync(header, cancellationToken).ConfigureAwait(false);

        var trailer = new byte[8];
        stream.Seek(length - 8, SeekOrigin.Begin);
        await stream.ReadExactlyAsync(trailer, cancellationToken).ConfigureAwait(false);

        if (!ParquetThriftFooterParser.HasValidMagic(header)
            || !ParquetThriftFooterParser.HasValidMagic(trailer.AsSpan(4, 4)))
        {
            throw new InvalidDataException("Payload is not a valid Parquet file (missing PAR1 header/footer magic).");
        }

        var footerLength = ParquetThriftFooterParser.ReadFooterLengthFromTrailer(trailer);
        if (footerLength > length - 12 || footerLength > maxBytes)
        {
            throw new InvalidDataException($"Invalid Parquet footer length: {footerLength}.");
        }

        var footerBytes = new byte[footerLength];
        stream.Seek(length - 8 - footerLength, SeekOrigin.Begin);
        await stream.ReadExactlyAsync(footerBytes, cancellationToken).ConfigureAwait(false);
        return ParquetThriftFooterParser.ParseFooterPayload(footerBytes).Metadata;
    }

    /// <summary>Reads a GeoParquet payload stream into a typed <see cref="VectorPayloadFeatureSet"/> with NetTopologySuite geometries.</summary>
    public async Task<VectorPayloadFeatureSet> ReadAsync(
        Stream stream,
        VectorPayloadReadOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(stream);
        var maxBytes = BoundedHttpContentReader.InMemory(options?.MaxPayloadBytes ?? DefaultMaxPayloadBytes);
        var bytes = await ReadAllBoundedAsync(stream, maxBytes, cancellationToken).ConfigureAwait(false);
        var parsed = ParquetThriftFooterParser.ParseFooter(bytes);

        var primaryColumnName = parsed.Metadata.Geo?.PrimaryColumn;
        GeoParquetColumnMetadata? primaryColumnMeta = null;
        if (primaryColumnName is not null && parsed.Metadata.Geo is { } geo)
        {
            geo.Columns.TryGetValue(primaryColumnName, out primaryColumnMeta);
        }

        if (primaryColumnMeta is { Encoding: { } encoding } && !string.Equals(encoding, "WKB", StringComparison.OrdinalIgnoreCase))
        {
            throw new NotSupportedException(
                $"The geometry column '{primaryColumnName}' has the encoding '{encoding}'. The built-in GeoParquet reader reads WKB.");
        }

        var schemaByName = parsed.Metadata.Columns.ToDictionary(static c => c.Name, StringComparer.Ordinal);
        var wkbReader = new WKBReader(NtsGeometryServices.Instance);
        var features = new List<VectorPayloadFeature>();
        var decodePlan = new RowGroupDecodePlan(schemaByName, primaryColumnName, primaryColumnMeta, FileSridOf(primaryColumnMeta), wkbReader, (int)Math.Max(maxBytes, MinPageLimit));

        foreach (var rowGroup in parsed.RowGroups)
        {
            cancellationToken.ThrowIfCancellationRequested();
            DecodeRowGroup(bytes, rowGroup, decodePlan, features);
        }

        return new VectorPayloadFeatureSet
        {
            Format = VectorPayloadFormat.GeoParquet,
            Features = features,
            NumberMatched = parsed.Metadata.RowCount,
            NumberReturned = features.Count,
            Extent = primaryColumnMeta?.BoundingBox,
            Crs = primaryColumnMeta?.Crs,
        }.ApplyQuery(options?.Query, new FileColumns(parsed.Metadata.Columns.Where(column => column.Name != primaryColumnName).Select(DescribeColumn)));
    }

    internal static KeyValuePair<string, FileColumnKind> DescribeColumn(ParquetSchemaColumn column) => KeyValuePair.Create(
        column.Name,
        column.ConvertedType switch
        {
            ParquetThriftFooterParser.DateTypeName => FileColumnKind.Time,
            _ when column.Decimal is { Precision: > FileColumns.MaximumDecimalDigits } => FileColumnKind.WideDecimal,
            _ when column.PhysicalType == ParquetTimestamp.Int96TypeName || ParquetTimestamp.FromTypeName(column.ConvertedType) is not null =>
                FileColumnKind.Time,
            _ when ParquetTimeOfDay.FromTypeName(column.ConvertedType) is not null => FileColumnKind.TimeOfDay,
            _ => FileColumnKind.Value,
        });

    private static void DecodeRowGroup(
        byte[] fileBytes,
        ParquetRowGroupMeta rowGroup,
        RowGroupDecodePlan plan,
        List<VectorPayloadFeature> output)
    {
        var rowCount = checked((int)rowGroup.NumRows);
        if (rowCount == 0)
        {
            return;
        }

        var decodedColumns = new Dictionary<string, object?[]>(StringComparer.Ordinal);
        foreach (var chunk in rowGroup.Columns)
        {
            plan.SchemaByName.TryGetValue(chunk.ColumnName, out var schemaCol);
            var ctx = new ParquetColumnDecodeContext(chunk, rowCount, schemaCol, plan.MaxPageBytes);
            decodedColumns[chunk.ColumnName] = ParquetPageDecoder.DecodeColumnChunk(fileBytes, ctx);
        }

        for (var r = 0; r < rowCount; r++)
        {
            output.Add(BuildFeatureRow(decodedColumns, r, plan));
        }
    }

    internal static VectorPayloadFeature BuildFeatureRow(
        Dictionary<string, object?[]> decodedColumns,
        int rowIndex,
        RowGroupDecodePlan plan)
    {
        NtsGeometry? geometry = null;
        var attributes = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
        foreach (var (colName, values) in decodedColumns)
        {
            var value = rowIndex < values.Length ? values[rowIndex] : null;
            if (plan.PrimaryColumnName is not null
                && string.Equals(colName, plan.PrimaryColumnName, StringComparison.Ordinal))
            {
                geometry = DecodeGeometryCell(value, plan.FileSrid, plan.WkbReader);
                continue;
            }

            attributes[colName] = ToJsonElement(value);
        }

        return new VectorPayloadFeature
        {
            Attributes = attributes,
            Geometry = geometry,
            Crs = plan.PrimaryColumnMeta?.Crs,
        };
    }

    // A geometry's own SRID counts only when the file declares no CRS.
    internal static int? FileSridOf(GeoParquetColumnMetadata? column)
        => column is null or { Srid: null, Crs: null, RawCrs: null } ? null : column.Srid ?? UnknownSrid;

    private static NtsGeometry? DecodeGeometryCell(object? value, int? fileSrid, WKBReader wkbReader)
    {
        if (value is not byte[] wkb || wkb.Length == 0)
        {
            return null;
        }

        var geom = wkbReader.Read(wkb);
        geom.SRID = fileSrid ?? Math.Max(geom.SRID, UnknownSrid);
        return geom;
    }

    private static JsonElement ToJsonElement(object? value)
    {
        using var ms = new MemoryStream();
        using (var writer = new Utf8JsonWriter(ms))
        {
            switch (value)
            {
                case null: writer.WriteNullValue(); break;
                case bool b: writer.WriteBooleanValue(b); break;
                case int i: writer.WriteNumberValue(i); break;
                case uint ui: writer.WriteNumberValue(ui); break;
                case long l: writer.WriteNumberValue(l); break;
                case ulong ul: writer.WriteNumberValue(ul); break;
                case double d when double.IsFinite(d): writer.WriteNumberValue(d); break;
                case double: writer.WriteNullValue(); break;
                case ParquetDecimal number: writer.WriteRawValue(number.ToString()); break;
                case string s: writer.WriteStringValue(s); break;
                case byte[] bytes: writer.WriteStringValue(Convert.ToBase64String(bytes)); break;
                default: writer.WriteStringValue(value.ToString()); break;
            }
        }

        using var doc = JsonDocument.Parse(ms.GetBuffer().AsMemory(0, (int)ms.Length));
        return doc.RootElement.Clone();
    }

    private static async Task<byte[]> ReadAllBoundedAsync(Stream stream, long maxBytes, CancellationToken cancellationToken)
    {
        using var payload = await BoundedHttpContentReader.TryCopyToMemoryAsync(stream, maxBytes, cancellationToken).ConfigureAwait(false);
        return payload?.ToArray() ?? throw new InvalidDataException(
            $"The GeoParquet payload is larger than the limit of {maxBytes} bytes. Raise {nameof(VectorPayloadReadOptions)}.{nameof(VectorPayloadReadOptions.MaxPayloadBytes)} to read it.");
    }

    internal sealed record RowGroupDecodePlan(
        Dictionary<string, ParquetSchemaColumn> SchemaByName,
        string? PrimaryColumnName,
        GeoParquetColumnMetadata? PrimaryColumnMeta,
        int? FileSrid,
        WKBReader WkbReader,
        int MaxPageBytes);
}
