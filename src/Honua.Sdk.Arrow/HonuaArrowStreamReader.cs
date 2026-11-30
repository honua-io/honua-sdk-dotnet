// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Buffers;
using System.Runtime.CompilerServices;
using Apache.Arrow;
using Apache.Arrow.Ipc;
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
            foreach (var batch in batches)
            {
                batch.Dispose();
            }

            throw;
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
            await foreach (var batch in ReadArrowFileBatchesAsync(stream, header, maxBytes, cancellationToken).ConfigureAwait(false))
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
        byte[] header,
        long maxBytes,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        Stream seekable;
        MemoryStream? ownedBuffer = null;
        if (stream.CanSeek)
        {
            stream.Position -= header.Length;
            seekable = stream;
        }
        else
        {
            ownedBuffer = await BufferArrowFileAsync(stream, header, maxBytes, cancellationToken).ConfigureAwait(false);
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

    private static async Task<MemoryStream> BufferArrowFileAsync(
        Stream stream,
        byte[] header,
        long maxBytes,
        CancellationToken cancellationToken)
    {
        if (header.Length > maxBytes)
        {
            throw new InvalidDataException($"Arrow IPC file payload exceeds the configured {maxBytes}-byte buffering limit.");
        }

        var buffered = new MemoryStream();
        try
        {
            await buffered.WriteAsync(header, cancellationToken).ConfigureAwait(false);
            await CopyBoundedAsync(stream, buffered, maxBytes, cancellationToken).ConfigureAwait(false);
            buffered.Position = 0;
            return buffered;
        }
        catch
        {
            await buffered.DisposeAsync().ConfigureAwait(false);
            throw;
        }
    }

    private static async Task CopyBoundedAsync(
        Stream source,
        MemoryStream destination,
        long maxBytes,
        CancellationToken cancellationToken)
    {
        var chunk = ArrayPool<byte>.Shared.Rent(64 * 1024);
        try
        {
            int read;
            while ((read = await source.ReadAsync(chunk.AsMemory(), cancellationToken).ConfigureAwait(false)) > 0)
            {
                if (destination.Length + read > maxBytes)
                {
                    throw new InvalidDataException(
                        $"Arrow IPC file payload exceeded the configured {maxBytes}-byte buffering limit.");
                }

                await destination.WriteAsync(chunk.AsMemory(0, read), cancellationToken).ConfigureAwait(false);
            }
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(chunk);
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
