// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Net;

namespace Honua.Sdk.Abstractions.Http;

internal sealed class GuardedResponseContent : HttpContent
{
    private readonly HttpContent _inner;
    private readonly RequestLimits _limits;

    public GuardedResponseContent(HttpContent inner, RequestLimits limits)
    {
        _inner = inner;
        _limits = limits;
        foreach (var header in inner.Headers)
        {
            Headers.TryAddWithoutValidation(header.Key, header.Value);
        }
    }

    protected override Task SerializeToStreamAsync(Stream stream, TransportContext? context) =>
        SerializeToStreamAsync(stream, context, CancellationToken.None);

    protected override async Task SerializeToStreamAsync(
        Stream stream, TransportContext? context, CancellationToken cancellationToken)
    {
        var body = await CreateContentReadStreamAsync(cancellationToken).ConfigureAwait(false);
        await using (body.ConfigureAwait(false))
        {
            await body.CopyToAsync(stream, cancellationToken).ConfigureAwait(false);
        }
    }

    protected override void SerializeToStream(Stream stream, TransportContext? context, CancellationToken cancellationToken)
    {
        using var body = CreateContentReadStream(cancellationToken);
        body.CopyTo(stream);
    }

    protected override bool TryComputeLength(out long length)
    {
        length = _inner.Headers.ContentLength ?? 0;
        return _inner.Headers.ContentLength is not null;
    }

    protected override Task<Stream> CreateContentReadStreamAsync() => CreateContentReadStreamAsync(CancellationToken.None);

    protected override async Task<Stream> CreateContentReadStreamAsync(CancellationToken cancellationToken)
    {
        using var wait = _limits.StartWait(cancellationToken);
        try
        {
            // Content that only knows how to serialize itself ignores the token while it is opened.
            var body = await _inner.ReadAsStreamAsync(wait.Token).WaitAsync(wait.Token).ConfigureAwait(false);
            return new GuardedResponseStream(body, _limits);
        }
        catch (Exception ex) when (RequestLimits.IsRequestFailure(ex))
        {
            throw _limits.Translate(ex, answered: true, cancellationToken);
        }
    }

    protected override Stream CreateContentReadStream(CancellationToken cancellationToken)
    {
        try
        {
            return new GuardedResponseStream(_inner.ReadAsStream(cancellationToken), _limits);
        }
        catch (Exception ex) when (RequestLimits.IsRequestFailure(ex))
        {
            throw _limits.Translate(ex, answered: true, cancellationToken);
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _inner.Dispose();
        }

        base.Dispose(disposing);
    }
}
