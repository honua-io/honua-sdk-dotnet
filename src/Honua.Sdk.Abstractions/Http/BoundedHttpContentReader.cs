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

internal static class BoundedHttpContentReader
{
    private const int MaxRentBytes = 64 * 1024;

    public static async Task<BoundedHttpStringRead> TryReadStringAsync(
        HttpContent content,
        long maxBytes,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(content);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(maxBytes, 0L);

        if (content.Headers.ContentLength is { } declared && declared > maxBytes)
        {
            return BoundedHttpStringRead.LimitExceeded(declared);
        }

        var stream = await content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
        await using (stream.ConfigureAwait(false))
        {
            var bytes = await ReadStreamWithinLimitAsync(stream, maxBytes, cancellationToken)
                .ConfigureAwait(false);
            if (bytes is null)
            {
                return BoundedHttpStringRead.LimitExceeded();
            }

            return new BoundedHttpStringRead(
                Exceeded: false,
                Text: DecodeString(bytes, content.Headers.ContentType?.CharSet),
                DeclaredContentLength: null);
        }
    }

    private static async Task<byte[]?> ReadStreamWithinLimitAsync(
        Stream stream,
        long maxBytes,
        CancellationToken cancellationToken)
    {
        using var buffered = new MemoryStream();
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
                    return buffered.ToArray();
                }

                if (buffered.Length + read > maxBytes)
                {
                    return null;
                }

                await buffered.WriteAsync(buffer.AsMemory(0, read), cancellationToken).ConfigureAwait(false);
            }
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }
    }

    private static string DecodeString(byte[] bytes, string? charSet)
    {
        var encoding = ResolveEncoding(charSet);
        var text = encoding.GetString(bytes);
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
