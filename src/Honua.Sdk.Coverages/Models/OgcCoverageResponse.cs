// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

namespace Honua.Sdk.Coverages.Models;

/// <summary>Response header metadata associated with an <see cref="OgcCoverageResponse"/>.</summary>
public sealed record OgcCoverageMetadata
{
    /// <summary>Response media type.</summary>
    public string? ContentType { get; init; }

    /// <summary>Response content length in bytes, when advertised.</summary>
    public long? ContentLength { get; init; }

    /// <summary>Parsed bounding box coordinates from the <c>Content-Bbox</c> header, when present.</summary>
    public IReadOnlyList<double>? ContentBbox { get; init; }

    /// <summary>CRS URI-reference from the <c>Content-Crs</c> header, when present.</summary>
    public string? ContentCrs { get; init; }

    /// <summary>Raw <c>Link</c> response header advertising self and alternate encodings, when present.</summary>
    public string? LinkHeader { get; init; }
}

/// <summary>Streaming response returned by an OGC API Coverages <c>/coverage</c> request.</summary>
public sealed class OgcCoverageResponse : IDisposable, IAsyncDisposable
{
    private readonly Stream _content;

    /// <summary>Initializes a new instance of <see cref="OgcCoverageResponse"/> owning <paramref name="content"/>.</summary>
    public OgcCoverageResponse(Stream content, OgcCoverageMetadata? metadata = null)
    {
        _content = content ?? throw new ArgumentNullException(nameof(content));
        ContentType = metadata?.ContentType;
        ContentLength = metadata?.ContentLength;
        ContentBbox = metadata?.ContentBbox;
        ContentCrs = metadata?.ContentCrs;
        LinkHeader = metadata?.LinkHeader;
    }

    /// <summary>Coverage payload stream owned by this response.</summary>
    public Stream Content => _content;

    /// <summary>Response media type.</summary>
    public string? ContentType { get; }

    /// <summary>Response content length in bytes, when reported by the server.</summary>
    public long? ContentLength { get; }

    /// <summary>Parsed bounding box from the <c>Content-Bbox</c> header, when present.</summary>
    public IReadOnlyList<double>? ContentBbox { get; }

    /// <summary>CRS URI-reference from the <c>Content-Crs</c> header, when present.</summary>
    public string? ContentCrs { get; }

    /// <summary>Raw <c>Link</c> response header advertising self and alternate encodings, when present.</summary>
    public string? LinkHeader { get; }

    /// <summary>Disposes the owned response stream.</summary>
    public void Dispose() => _content.Dispose();

    /// <summary>Asynchronously disposes the owned response stream.</summary>
    public ValueTask DisposeAsync() => _content.DisposeAsync();
}
