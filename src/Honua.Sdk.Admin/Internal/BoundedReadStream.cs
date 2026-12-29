// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Buffers;
using System.Text;
using Honua.Sdk.Admin.Exceptions;

namespace Honua.Sdk.Admin.Internal;

internal sealed class BoundedReadStream : Stream
{
    private const int DefaultErrorBodyCapBytes = 1024 * 1024;
    private readonly Stream _inner;
    private readonly long _maxBytes;
    private readonly string _operation;
    private long _bytesRead;

    public BoundedReadStream(Stream inner, long maxBytes, string operation)
    {
        ArgumentNullException.ThrowIfNull(inner);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(maxBytes, 0L);

        _inner = inner;
        _maxBytes = maxBytes;
        _operation = operation;
    }

    public override bool CanRead => _inner.CanRead;
    public override bool CanSeek => false;
    public override bool CanWrite => false;
    public override long Length => throw new NotSupportedException();
    public override long Position
    {
        get => _bytesRead;
        set => throw new NotSupportedException();
    }

    public override void Flush() => _inner.Flush();
    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
    public override void SetLength(long value) => throw new NotSupportedException();
    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

    public override int Read(byte[] buffer, int offset, int count)
    {
        ArgumentNullException.ThrowIfNull(buffer);
        var toRead = ComputeSafeReadCount(count);
        var read = _inner.Read(buffer, offset, toRead);
        TrackRead(read);
        return read;
    }

    public override async Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(buffer);
        var toRead = ComputeSafeReadCount(count);
        var read = await _inner.ReadAsync(buffer.AsMemory(offset, toRead), cancellationToken).ConfigureAwait(false);
        TrackRead(read);
        return read;
    }

    public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
    {
        var toRead = ComputeSafeReadCount(buffer.Length);
        var read = await _inner.ReadAsync(buffer[..toRead], cancellationToken).ConfigureAwait(false);
        TrackRead(read);
        return read;
    }

    public override void Close()
    {
        _inner.Dispose();
        base.Close();
    }

    public override async ValueTask DisposeAsync()
    {
        await _inner.DisposeAsync().ConfigureAwait(false);
        await base.DisposeAsync().ConfigureAwait(false);
    }

    private int ComputeSafeReadCount(int requested)
    {
        if (requested <= 0)
        {
            return requested;
        }

        var remaining = _maxBytes - _bytesRead;
        if (remaining < 0)
        {
            return 1;
        }

        var remainingPlusOne = remaining == long.MaxValue ? long.MaxValue : remaining + 1;
        return (int)Math.Min(requested, remainingPlusOne);
    }

    private void TrackRead(int read)
    {
        if (read <= 0)
        {
            return;
        }

        _bytesRead += read;
        if (_bytesRead > _maxBytes)
        {
            throw new HonuaAdminOperationException(
                $"Download exceeded the maximum allowed size of {_maxBytes} bytes.",
                _operation);
        }
    }

    internal static async Task<string> ReadBoundedErrorBodyAsync(
        HttpContent content,
        CancellationToken cancellationToken,
        int maxBytes = DefaultErrorBodyCapBytes)
    {
        var stream = await content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
        await using (stream.ConfigureAwait(false))
        {
            using var ms = new MemoryStream();
            var buffer = ArrayPool<byte>.Shared.Rent(Math.Min(maxBytes, 16 * 1024));
            try
            {
                while (ms.Length < maxBytes)
                {
                    var remaining = (int)(maxBytes - ms.Length);
                    var read = await stream.ReadAsync(buffer.AsMemory(0, Math.Min(buffer.Length, remaining)), cancellationToken).ConfigureAwait(false);
                    if (read == 0)
                    {
                        break;
                    }

                    await ms.WriteAsync(buffer.AsMemory(0, read), cancellationToken).ConfigureAwait(false);
                }

                return Encoding.UTF8.GetString(ms.GetBuffer(), 0, (int)ms.Length);
            }
            finally
            {
                ArrayPool<byte>.Shared.Return(buffer);
            }
        }
    }
}
