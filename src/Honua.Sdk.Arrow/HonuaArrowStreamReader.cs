// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Runtime.CompilerServices;
using Apache.Arrow;
using Apache.Arrow.Ipc;
using Honua.Sdk.Abstractions.Http;
using Honua.Sdk.Arrow.Internal;

namespace Honua.Sdk.Arrow;

/// <summary>AOT-safe Apache Arrow IPC reader over Honua columnar feature streams.</summary>
public static class HonuaArrowStreamReader
{
    /// <summary>Default maximum number of bytes buffered when reading a non-seekable Arrow IPC file payload (64 MiB).</summary>
    public const long DefaultMaxBytes = 64L * 1024 * 1024;

    private static ReadOnlySpan<byte> ArrowFileMagic => "ARROW1"u8;

    /// <summary>Streams Apache Arrow record batches from an IPC stream or IPC file payload; callers own disposing each batch.</summary>
    public static IAsyncEnumerable<RecordBatch> ReadArrowBatchesAsync(
        Stream stream,
        CancellationToken cancellationToken = default)
        => ReadArrowBatchesAsync(stream, DefaultMaxBytes, cancellationToken);

    /// <summary>Streams Apache Arrow record batches from an IPC stream or IPC file payload, capping non-seekable file buffering at <paramref name="maxBytes"/>; callers own disposing each batch.</summary>
    public static IAsyncEnumerable<RecordBatch> ReadArrowBatchesAsync(
        Stream stream,
        long maxBytes,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(stream);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(maxBytes, 0L);

        return ReadArrowBatchesCoreAsync(stream, maxBytes, cancellationToken);
    }

    /// <summary>Reads all Apache Arrow record batches from a stream into a list; callers own disposing each batch.</summary>
    public static Task<IReadOnlyList<RecordBatch>> ReadAllArrowBatchesAsync(
        Stream stream,
        CancellationToken cancellationToken = default)
        => ReadAllArrowBatchesAsync(stream, DefaultMaxBytes, cancellationToken);

    /// <summary>Reads all Apache Arrow record batches from a stream into a list, capping non-seekable file buffering at <paramref name="maxBytes"/>; callers own disposing each batch.</summary>
    public static async Task<IReadOnlyList<RecordBatch>> ReadAllArrowBatchesAsync(
        Stream stream,
        long maxBytes,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(stream);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(maxBytes, 0L);

        var batches = new List<RecordBatch>();
        try
        {
            await foreach (var batch in ReadArrowBatchesCoreAsync(stream, maxBytes, cancellationToken).ConfigureAwait(false))
            {
                batches.Add(batch);
            }

            return batches;
        }
        catch
        {
            DisposeAll(batches);
            throw;
        }
    }

    internal static void DisposeAll(IEnumerable<RecordBatch> batches)
    {
        foreach (var batch in batches)
        {
            batch.Dispose();
        }
    }

    private static async IAsyncEnumerable<RecordBatch> ReadArrowBatchesCoreAsync(
        Stream stream,
        long maxBytes,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var header = new byte[ArrowFileMagic.Length];
        var headerLength = await ReadExactUpToAsync(stream, header, cancellationToken).ConfigureAwait(false);
        if (headerLength == 0)
        {
            yield break;
        }

        if (headerLength == ArrowFileMagic.Length && header.AsSpan().SequenceEqual(ArrowFileMagic))
        {
            using var prefixedFile = stream.CanSeek ? null : new PrefixedReadStream(stream, header, headerLength);
            if (stream.CanSeek)
            {
                stream.Position -= header.Length;
            }

            await foreach (var batch in ReadArrowFileBatchesAsync(prefixedFile ?? stream, maxBytes, cancellationToken).ConfigureAwait(false))
            {
                yield return batch;
            }

            yield break;
        }

        using var prefixed = new PrefixedReadStream(stream, header, headerLength);
        using var reader = new ArrowStreamReader(prefixed, leaveOpen: true);
        while (await reader.ReadNextRecordBatchAsync(cancellationToken).ConfigureAwait(false) is { } batch)
        {
            yield return batch;
        }
    }

    private static async IAsyncEnumerable<RecordBatch> ReadArrowFileBatchesAsync(
        Stream stream,
        long maxBytes,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        MemoryStream? ownedBuffer = null;
        Stream seekable;
        if (stream.CanSeek)
        {
            seekable = stream;
        }
        else
        {
            ownedBuffer = await BoundedHttpContentReader.TryCopyToMemoryAsync(stream, maxBytes, cancellationToken)
                .ConfigureAwait(false)
                ?? throw new InvalidDataException($"Arrow IPC file payload exceeded the {BoundedHttpContentReader.InMemory(maxBytes)}-byte buffering limit.");
            seekable = ownedBuffer;
        }

        try
        {
            using var reader = new ArrowFileReader(seekable, leaveOpen: true);
            cancellationToken.ThrowIfCancellationRequested();
            var batchCount = await reader.RecordBatchCountAsync().ConfigureAwait(false);
            for (var index = 0; index < batchCount; index++)
            {
                yield return await reader.ReadRecordBatchAsync(index, cancellationToken).ConfigureAwait(false);
            }
        }
        finally
        {
            if (ownedBuffer is not null)
            {
                await ownedBuffer.DisposeAsync().ConfigureAwait(false);
            }
        }
    }

    private static async Task<int> ReadExactUpToAsync(
        Stream stream,
        byte[] buffer,
        CancellationToken cancellationToken)
    {
        var totalRead = 0;
        while (totalRead < buffer.Length)
        {
            var read = await stream.ReadAsync(buffer.AsMemory(totalRead), cancellationToken).ConfigureAwait(false);
            if (read == 0)
            {
                break;
            }

            totalRead += read;
        }

        return totalRead;
    }
}
