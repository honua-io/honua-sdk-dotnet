// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Buffers.Binary;
using System.Runtime.CompilerServices;
using Honua.Sdk.Geometry.Vector.Internal;
using NetTopologySuite;

namespace Honua.Sdk.Geometry.Vector;

/// <summary>Pure .NET, AOT-safe streaming reader for FlatGeobuf v3 feature payloads.</summary>
public sealed class FlatGeobufVectorPayloadReader : IVectorPayloadReader
{
    private const int DefaultMaxMessageBytes = 32 * 1024 * 1024;

    /// <summary>Shared singleton reader instance.</summary>
    public static FlatGeobufVectorPayloadReader Instance { get; } = new();

    /// <summary>Payload format handled by this reader.</summary>
    public VectorPayloadFormat Format => VectorPayloadFormat.FlatGeobuf;

    /// <summary>Reads the FlatGeobuf v3 header metadata from the start of a stream.</summary>
    public static async Task<FlatGeobufHeaderMetadata> ReadHeaderAsync(
        Stream stream,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(stream);

        var magic = new byte[8];
        await ReadExactOrThrowAsync(stream, magic, "FlatGeobuf magic header", cancellationToken).ConfigureAwait(false);
        FlatGeobufBinaryDecoder.ValidateMagic(magic);

        var headerBytes = await ReadSizePrefixedMessageAsync(stream, DefaultMaxMessageBytes, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidDataException("FlatGeobuf stream ended before header message.");

        return FlatGeobufBinaryDecoder.DecodeHeader(headerBytes);
    }

    /// <summary>Streams FlatGeobuf v3 features sequentially without materializing the full dataset in memory.</summary>
    public static async IAsyncEnumerable<VectorPayloadFeature> ReadStreamingAsync(
        Stream stream,
        VectorPayloadReadOptions? options = null,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(stream);
        if (!string.IsNullOrWhiteSpace(options?.Query?.OrderBy))
        {
            throw new NotSupportedException("Rows are streamed in the order of the file. Use ReadAsync to order them.");
        }

        var header = await ReadHeaderAsync(stream, cancellationToken).ConfigureAwait(false);
        var indexBytes = FlatGeobufBinaryDecoder.ComputeSpatialIndexSize(header.FeaturesCount, header.IndexNodeSize);
        if (indexBytes > 0)
        {
            await SkipBytesAsync(stream, indexBytes, cancellationToken).ConfigureAwait(false);
        }

        var factory = options?.GeometryFactory ?? NtsGeometryServices.Instance.CreateGeometryFactory(header.Srid ?? 0);
        var query = options?.Query ?? new VectorPayloadQuery();
        var isSelected = VectorPayloadSelection.Filter(query, ColumnsOf(header), header.Crs);
        var rowsToSkip = query.Offset;
        var rowsToReturn = query.Limit ?? int.MaxValue;
        var rowsRead = 0UL;
        while (rowsToReturn > 0)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var featureBytes = await ReadSizePrefixedMessageAsync(stream, DefaultMaxMessageBytes, cancellationToken).ConfigureAwait(false);
            if (featureBytes is null)
            {
                RequireEveryFeature(header, rowsRead);
                yield break;
            }

            rowsRead++;

            var feature = FlatGeobufBinaryDecoder.DecodeFeature(featureBytes, header, factory);
            if (!isSelected(feature) || rowsToSkip-- > 0)
            {
                continue;
            }

            yield return feature;
            rowsToReturn--;
        }
    }

    /// <summary>Reads an entire FlatGeobuf v3 payload stream into a typed <see cref="VectorPayloadFeatureSet"/>.</summary>
    public async Task<VectorPayloadFeatureSet> ReadAsync(
        Stream stream,
        VectorPayloadReadOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(stream);

        var header = await ReadHeaderAsync(stream, cancellationToken).ConfigureAwait(false);
        var indexBytes = FlatGeobufBinaryDecoder.ComputeSpatialIndexSize(header.FeaturesCount, header.IndexNodeSize);
        if (indexBytes > 0)
        {
            await SkipBytesAsync(stream, indexBytes, cancellationToken).ConfigureAwait(false);
        }

        var factory = options?.GeometryFactory ?? NtsGeometryServices.Instance.CreateGeometryFactory(header.Srid ?? 0);
        var features = new List<VectorPayloadFeature>();
        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var featureBytes = await ReadSizePrefixedMessageAsync(stream, DefaultMaxMessageBytes, cancellationToken).ConfigureAwait(false);
            if (featureBytes is null)
            {
                break;
            }

            features.Add(FlatGeobufBinaryDecoder.DecodeFeature(featureBytes, header, factory));
        }

        RequireEveryFeature(header, (ulong)features.Count);
        return new VectorPayloadFeatureSet
        {
            Format = VectorPayloadFormat.FlatGeobuf,
            Features = features,
            NumberMatched = header.FeaturesCount > 0 && header.FeaturesCount <= long.MaxValue
                ? (long)header.FeaturesCount
                : features.Count,
            NumberReturned = features.Count,
            Extent = header.Envelope,
            Crs = header.Crs,
        }.ApplyQuery(options?.Query, ColumnsOf(header));
    }

    // A count of zero means that the writer did not know it.
    private static void RequireEveryFeature(FlatGeobufHeaderMetadata header, ulong featuresRead)
    {
        if (featuresRead < header.FeaturesCount)
        {
            throw new InvalidDataException($"The FlatGeobuf file ends after {featuresRead} of {header.FeaturesCount} features.");
        }
    }

    private static FileColumns ColumnsOf(FlatGeobufHeaderMetadata header) => new(header.Columns.Select(
        static column => KeyValuePair.Create(
            column.Name, column.Type == FlatGeobufColumnType.DateTime ? FileColumnKind.Time : FileColumnKind.Value)));

    private static async Task<byte[]?> ReadSizePrefixedMessageAsync(
        Stream stream,
        int maxMessageBytes,
        CancellationToken cancellationToken)
    {
        var sizeBuffer = new byte[4];
        var read = await ReadAtMostAsync(stream, sizeBuffer, cancellationToken).ConfigureAwait(false);
        if (read == 0)
        {
            return null;
        }

        if (read < 4)
        {
            throw new InvalidDataException("Truncated FlatGeobuf message size prefix.");
        }

        var length = BinaryPrimitives.ReadUInt32LittleEndian(sizeBuffer);
        if (length == 0 || length > (uint)maxMessageBytes)
        {
            throw new InvalidDataException($"FlatGeobuf message size {length} is invalid or exceeds {maxMessageBytes} bytes.");
        }

        var payload = new byte[length];
        await ReadExactOrThrowAsync(stream, payload, "FlatGeobuf message payload", cancellationToken).ConfigureAwait(false);
        return payload;
    }

    private static async Task SkipBytesAsync(Stream stream, ulong count, CancellationToken cancellationToken)
    {
        if (stream.CanSeek && count <= long.MaxValue)
        {
            stream.Seek((long)count, SeekOrigin.Current);
            return;
        }

        var discard = new byte[8192];
        var remaining = count;
        while (remaining > 0)
        {
            var chunk = (int)Math.Min((ulong)discard.Length, remaining);
            var read = await stream.ReadAsync(discard.AsMemory(0, chunk), cancellationToken).ConfigureAwait(false);
            if (read == 0)
            {
                throw new InvalidDataException("Unexpected end of FlatGeobuf stream while skipping spatial index.");
            }

            remaining -= (ulong)read;
        }
    }

    private static async Task<int> ReadAtMostAsync(Stream stream, byte[] buffer, CancellationToken cancellationToken)
    {
        var total = 0;
        while (total < buffer.Length)
        {
            var read = await stream.ReadAsync(buffer.AsMemory(total), cancellationToken).ConfigureAwait(false);
            if (read == 0)
            {
                break;
            }

            total += read;
        }

        return total;
    }

    private static async Task ReadExactOrThrowAsync(
        Stream stream,
        byte[] buffer,
        string label,
        CancellationToken cancellationToken)
    {
        var total = await ReadAtMostAsync(stream, buffer, cancellationToken).ConfigureAwait(false);
        if (total < buffer.Length)
        {
            throw new InvalidDataException($"Unexpected end of stream while reading {label}.");
        }
    }
}
