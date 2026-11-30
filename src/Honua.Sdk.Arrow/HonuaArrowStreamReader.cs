// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Runtime.CompilerServices;
using Apache.Arrow;
using Apache.Arrow.Ipc;
using Honua.Sdk.Arrow.Internal;

namespace Honua.Sdk.Arrow;

/// <summary>AOT-safe Apache Arrow IPC reader over Honua columnar feature streams.</summary>
public static class HonuaArrowStreamReader
{
    private static ReadOnlySpan<byte> ArrowFileMagic => "ARROW1"u8;

    /// <summary>Streams Apache Arrow record batches from an IPC stream or IPC file payload; callers own disposing each batch.</summary>
    public static async IAsyncEnumerable<RecordBatch> ReadArrowBatchesAsync(
        Stream stream,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(stream);

        var header = new byte[ArrowFileMagic.Length];
        var headerLength = await ReadExactUpToAsync(stream, header, cancellationToken).ConfigureAwait(false);
        if (headerLength == 0)
        {
            yield break;
        }

        if (headerLength == ArrowFileMagic.Length && header.AsSpan().SequenceEqual(ArrowFileMagic))
        {
            await foreach (var batch in ReadArrowFileBatchesAsync(stream, header, cancellationToken).ConfigureAwait(false))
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

    /// <summary>Reads all Apache Arrow record batches from a stream into a list; callers own disposing each batch.</summary>
    public static async Task<IReadOnlyList<RecordBatch>> ReadAllArrowBatchesAsync(
        Stream stream,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(stream);

        var batches = new List<RecordBatch>();
        try
        {
            await foreach (var batch in ReadArrowBatchesAsync(stream, cancellationToken).ConfigureAwait(false))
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

    private static async IAsyncEnumerable<RecordBatch> ReadArrowFileBatchesAsync(
        Stream stream,
        byte[] header,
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
            ownedBuffer = new MemoryStream();
            await ownedBuffer.WriteAsync(header, cancellationToken).ConfigureAwait(false);
            await stream.CopyToAsync(ownedBuffer, cancellationToken).ConfigureAwait(false);
            ownedBuffer.Position = 0;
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
