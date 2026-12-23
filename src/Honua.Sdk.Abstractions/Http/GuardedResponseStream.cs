// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

namespace Honua.Sdk.Abstractions.Http;

// Only a pending read counts against the limit, so a caller that is slow to consume never times out.
internal sealed class GuardedResponseStream(Stream inner, RequestLimits limits) : Stream
{
    private CancellationTokenSource _wait = new();
    private volatile bool _disposed;

    public override bool CanRead => inner.CanRead;

    public override bool CanSeek => inner.CanSeek;

    public override bool CanWrite => false;

    public override long Length => inner.Length;

    public override long Position
    {
        get => inner.Position;
        set => inner.Position = value;
    }

    public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var wait = StartWait();
        using var caller = cancellationToken.UnsafeRegister(static source => ((CancellationTokenSource)source!).Cancel(), wait);
        try
        {
            return await inner.ReadAsync(buffer, wait.Token).ConfigureAwait(false);
        }
        catch (Exception ex) when (RequestLimits.IsRequestFailure(ex) || (wait.IsCancellationRequested && ex is ObjectDisposedException))
        {
            throw Translate(ex, wait, cancellationToken);
        }
        finally
        {
            StopWait();
        }
    }

    public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
        ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

    public override int Read(byte[] buffer, int offset, int count)
    {
        ValidateBufferArguments(buffer, offset, count);
        return Read(buffer.AsSpan(offset, count));
    }

    public override int Read(Span<byte> buffer)
    {
        var wait = StartWait();
        using var expiry = wait.Token.UnsafeRegister(static stream => ((Stream)stream!).Dispose(), inner);
        try
        {
            var read = inner.Read(buffer);
            return wait.IsCancellationRequested ? throw limits.Expired(new TimeoutException(), answered: true) : read;
        }
        catch (Exception ex) when (RequestLimits.IsRequestFailure(ex) || (wait.IsCancellationRequested && ex is ObjectDisposedException))
        {
            throw Translate(ex, wait, CancellationToken.None);
        }
        finally
        {
            StopWait();
        }
    }

    public override void Flush() => inner.Flush();

    public override long Seek(long offset, SeekOrigin origin) => inner.Seek(offset, origin);

    public override void SetLength(long value) => throw new NotSupportedException();

    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

    protected override void Dispose(bool disposing)
    {
        if (disposing && !_disposed)
        {
            _disposed = true;
            inner.Dispose();
            _wait.Dispose();
        }

        base.Dispose(disposing);
    }

    private CancellationTokenSource StartWait()
    {
        if (!_wait.TryReset())
        {
            _wait.Dispose();
            _wait = new CancellationTokenSource();
        }

        _wait.CancelAfter(limits.NextWait());
        return _wait;
    }

    private void StopWait()
    {
        if (!_disposed)
        {
            _wait.CancelAfter(Timeout.InfiniteTimeSpan);
        }
    }

    private Exception Translate(Exception exception, CancellationTokenSource wait, CancellationToken callerToken) =>
        wait.IsCancellationRequested && !callerToken.IsCancellationRequested
            ? limits.Expired(exception, answered: true)
            : limits.Translate(exception, answered: true, callerToken);
}
