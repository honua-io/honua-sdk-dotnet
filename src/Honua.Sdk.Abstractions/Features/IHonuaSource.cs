// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

namespace Honua.Sdk.Abstractions.Features;

/// <summary>
/// Source-oriented runtime handle over one protocol-backed feature provider.
/// </summary>
public interface IHonuaSource
{
    /// <summary>Serializable source descriptor.</summary>
    SourceDescriptor Descriptor { get; }

    /// <summary>Canonical capabilities supported by this source handle.</summary>
    IReadOnlyList<string> Capabilities { get; }

    /// <summary>
    /// Retrieves this source descriptor enriched with provider-neutral schema and discovered capabilities when available.
    /// </summary>
    Task<SourceDescriptor> GetDescriptorAsync(CancellationToken cancellationToken = default)
        => Task.FromResult(Descriptor);

    /// <summary>Executes a feature query and returns one page.</summary>
    Task<FeatureQueryResult> QueryAsync(SourceQuery? query = null, CancellationToken cancellationToken = default);

    /// <summary>Executes a feature query and returns provider-neutral result pages.</summary>
    IAsyncEnumerable<FeatureQueryResult> QueryPagesAsync(SourceQuery? query = null, CancellationToken cancellationToken = default);

    /// <summary>Drains feature query pages into one result envelope.</summary>
    Task<FeatureQueryResult> QueryAllAsync(SourceQuery? query = null, CancellationToken cancellationToken = default);

    /// <summary>Queries feature/object identifiers for records matching a request.</summary>
    Task<IReadOnlyList<string>> QueryObjectIdsAsync(SourceQuery? query = null, CancellationToken cancellationToken = default);

    /// <summary>Applies add, update, and delete feature edits against this source.</summary>
    Task<FeatureEditResponse> ApplyEditsAsync(FeatureEditRequest request, CancellationToken cancellationToken = default);

    /// <summary>
    /// Returns the native protocol client when the requested protocol matches this source.
    /// </summary>
    object? Protocol(string protocolId);

    /// <summary>
    /// Returns the typed native protocol client when the requested protocol and client type match.
    /// </summary>
    /// <typeparam name="TClient">Expected native client type.</typeparam>
    TClient? Protocol<TClient>(string? protocolId = null)
        where TClient : class;
}
