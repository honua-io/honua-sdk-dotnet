// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Buffers;
using System.Text;

namespace Honua.Sdk.Abstractions.Http;

internal readonly record struct BoundedHttpStringRead(bool Exceeded, string? Text, long? DeclaredContentLength)
{
    public static BoundedHttpStringRead LimitExceeded(long? declaredContentLength = null)
        => new(Exceeded: true, Text: null, DeclaredContentLength: declaredContentLength);
}

internal readonly record struct BoundedHttpBytesRead(bool Exceeded, MemoryStream? Buffer, long? DeclaredContentLength)
{
    public static BoundedHttpBytesRead LimitExceeded(long? declaredContentLength = null)
        => new(Exceeded: true, Buffer: null, DeclaredContentLength: declaredContentLength);
}

internal static class BoundedHttpContentReader
{
    private const int MaxRentBytes = 64 * 1024;

    public static async Task<BoundedHttpStringRead> TryReadStringAsync(
        HttpContent content,
        long maxBytes,
        CancellationToken cancellationToken)
    {
        var bytesRead = await TryReadBytesAsync(content, maxBytes, cancellationToken).ConfigureAwait(false);
        if (bytesRead.Exceeded)
        {
            return BoundedHttpStringRead.LimitExceeded(bytesRead.DeclaredContentLength);
        }

        using var buffer = bytesRead.Buffer!;
        return new BoundedHttpStringRead(
            Exceeded: false,
            Text: DecodeString(buffer, content.Headers.ContentType?.CharSet),
            DeclaredContentLength: null);
    }

    public static async Task<BoundedHttpBytesRead> TryReadBytesAsync(
        HttpContent content,
        long maxBytes,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(content);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(maxBytes, 0L);

        if (content.Headers.ContentLength is { } declared && declared > maxBytes)
        {
            return BoundedHttpBytesRead.LimitExceeded(declared);
        }

        var stream = await content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
        await using (stream.ConfigureAwait(false))
        {
            var buffered = await TryCopyToMemoryAsync(stream, maxBytes, cancellationToken).ConfigureAwait(false);
            return buffered is null
                ? BoundedHttpBytesRead.LimitExceeded()
                : new BoundedHttpBytesRead(Exceeded: false, Buffer: buffered, DeclaredContentLength: null);
        }
    }

    public static async Task<MemoryStream?> TryCopyToMemoryAsync(
        Stream stream,
        long maxBytes,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(stream);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(maxBytes, 0L);

        var buffered = new MemoryStream();
        var buffer = ArrayPool<byte>.Shared.Rent((int)Math.Min(maxBytes, MaxRentBytes));
        try
        {
            while (true)
            {
                var remainingPlusOne = (maxBytes - buffered.Length) + 1;
                var toRead = (int)Math.Min(buffer.Length, remainingPlusOne);
                var read = await stream.ReadAsync(buffer.AsMemory(0, toRead), cancellationToken).ConfigureAwait(false);
                if (read == 0)
                {
                    buffered.Position = 0;
                    return buffered;
                }

                if (buffered.Length + read > maxBytes)
                {
                    await buffered.DisposeAsync().ConfigureAwait(false);
                    return null;
                }

                await buffered.WriteAsync(buffer.AsMemory(0, read), cancellationToken).ConfigureAwait(false);
            }
        }
        catch
        {
            await buffered.DisposeAsync().ConfigureAwait(false);
            throw;
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }
    }

    public static CancellationTokenSource? CreateReadTimeoutSource(TimeSpan timeout, CancellationToken cancellationToken)
    {
        if (timeout <= TimeSpan.Zero || timeout == Timeout.InfiniteTimeSpan)
        {
            return null;
        }

        var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        linked.CancelAfter(timeout);
        return linked;
    }

    private static string DecodeString(MemoryStream buffer, string? charSet)
    {
        var encoding = ResolveEncoding(charSet);
        var text = encoding.GetString(buffer.GetBuffer(), 0, (int)buffer.Length);
        return text.Length > 0 && text[0] == '\uFEFF' ? text[1..] : text;
    }

    private static Encoding ResolveEncoding(string? charSet)
    {
        if (string.IsNullOrWhiteSpace(charSet))
        {
            return Encoding.UTF8;
        }

        try
        {
            return Encoding.GetEncoding(charSet.Trim('"'));
        }
        catch (ArgumentException)
        {
            return Encoding.UTF8;
        }
    }
}
