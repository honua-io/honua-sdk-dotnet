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
    public const long DefaultMaxResponseBytes = 64L * 1024 * 1024;
    public const int DefaultMaxErrorBytes = 256 * 1024;
    private const int MaxRentBytes = 64 * 1024;
    private const long LongestString = 0x3FFFFFDF;

    // A caller can set a limit that no array or string can reach; the limit in effect is then the smaller one.
    public static long InMemory(long maxBytes) => Math.Min(maxBytes, Array.MaxLength);

    public static long InText(long maxBytes) => Math.Min(maxBytes, LongestString);

    public static Task<string> ReadResponseStringAsync(
        HttpResponseMessage response,
        CancellationToken cancellationToken,
        long maxBytes = DefaultMaxResponseBytes)
    {
        ArgumentNullException.ThrowIfNull(response);
        return response.IsSuccessStatusCode
            ? ReadSuccessStringAsync(response, maxBytes, cancellationToken)
            : ReadBoundedErrorStringAsync(response.Content, cancellationToken);
    }

    private static async Task<string> ReadSuccessStringAsync(
        HttpResponseMessage response,
        long maxBytes,
        CancellationToken cancellationToken)
    {
        var read = await TryReadStringAsync(response.Content, maxBytes, cancellationToken).ConfigureAwait(false);
        return read.Exceeded ? throw TooLarge(response, read.DeclaredContentLength, InText(maxBytes)) : read.Text!;
    }

    public static async Task<byte[]> ReadSuccessBytesAsync(
        HttpResponseMessage response,
        long maxBytes,
        CancellationToken cancellationToken)
    {
        using var buffer = await ReadSuccessStreamAsync(response, maxBytes, cancellationToken).ConfigureAwait(false);
        return buffer.ToArray();
    }

    public static async Task<MemoryStream> ReadSuccessStreamAsync(
        HttpResponseMessage response,
        long maxBytes,
        CancellationToken cancellationToken)
    {
        var read = await TryReadBytesAsync(response.Content, maxBytes, cancellationToken).ConfigureAwait(false);
        return read.Buffer ?? throw TooLarge(response, read.DeclaredContentLength, maxBytes);
    }

    public static HonuaHttpException TooLarge(HttpResponseMessage response, long? declared, long maxBytes)
    {
        var size = declared is null ? string.Empty : $" ({declared} bytes)";
        return new HonuaHttpException(
            $"HTTP response body{size} exceeded the maximum allowed size of {InMemory(maxBytes)} bytes.",
            HonuaHttpFailure.ResponseTooLarge(response));
    }

    public static async Task<string> ReadBoundedErrorStringAsync(
        HttpContent content,
        CancellationToken cancellationToken,
        int maxBytes = DefaultMaxErrorBytes)
    {
        ArgumentNullException.ThrowIfNull(content);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(maxBytes, 0);

        var stream = await content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
        await using (stream.ConfigureAwait(false))
        {
            using var buffered = new MemoryStream();
            var rented = ArrayPool<byte>.Shared.Rent(Math.Min(maxBytes, MaxRentBytes));
            try
            {
                while (buffered.Length < maxBytes)
                {
                    var remaining = maxBytes - (int)buffered.Length;
                    var read = await stream.ReadAsync(rented.AsMemory(0, Math.Min(rented.Length, remaining)), cancellationToken).ConfigureAwait(false);
                    if (read == 0)
                    {
                        break;
                    }

                    await buffered.WriteAsync(rented.AsMemory(0, read), cancellationToken).ConfigureAwait(false);
                }

                return DecodeString(buffered, content.Headers.ContentType?.CharSet);
            }
            finally
            {
                ArrayPool<byte>.Shared.Return(rented);
            }
        }
    }

    public static async Task<BoundedHttpStringRead> TryReadStringAsync(
        HttpContent content,
        long maxBytes,
        CancellationToken cancellationToken)
    {
        var bytesRead = await TryReadBytesAsync(content, InText(maxBytes), cancellationToken).ConfigureAwait(false);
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

        if (content.Headers.ContentLength is { } declared && declared > InMemory(maxBytes))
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

        maxBytes = InMemory(maxBytes);
        var buffered = new MemoryStream();
        var buffer = ArrayPool<byte>.Shared.Rent((int)Math.Min(maxBytes, MaxRentBytes));
        try
        {
            while (true)
            {
                var remaining = maxBytes - buffered.Length;
                var toRead = remaining < buffer.Length ? (int)remaining + 1 : buffer.Length;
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

    private static string DecodeString(MemoryStream buffer, string? charSet)
    {
        if (string.IsNullOrWhiteSpace(charSet))
        {
            buffer.Position = 0;
            using var reader = new StreamReader(buffer, Encoding.UTF8, detectEncodingFromByteOrderMarks: true, leaveOpen: true);
            return reader.ReadToEnd();
        }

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
