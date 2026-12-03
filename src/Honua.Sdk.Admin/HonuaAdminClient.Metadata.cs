// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Net.Http.Json;
using System.Text.Json;
using Honua.Sdk.Abstractions;
using Honua.Sdk.Admin.Exceptions;
using Honua.Sdk.Admin.Models;
using Honua.Sdk.Abstractions.Http;

namespace Honua.Sdk.Admin;

public sealed partial class HonuaAdminClient
{
    /// <summary>Lists metadata resources with optional kind and namespace filters.</summary>
    public async Task<IReadOnlyList<MetadataResource>> ListMetadataResourcesAsync(string? kind = null, string? ns = null, CancellationToken cancellationToken = default)
    {
        var query = BuildQuery(("kind", kind), ("namespace", ns));
        var data = await GetAsync<MetadataResource[]>(
            $"{ApiPrefix}/metadata/resources{query}",
            HonuaAdminJsonContext.Default.ApiResponseMetadataResourceArray,
            cancellationToken).ConfigureAwait(false);
        return data ?? [];
    }

    /// <summary>Gets a metadata resource and its current ETag.</summary>
    public async Task<(MetadataResource Resource, string? ETag)> GetMetadataResourceAsync(string kind, string ns, string name, CancellationToken cancellationToken = default)
    {
        var url = $"{ApiPrefix}/metadata/resources/{HonuaPathSegment.Escape(kind, nameof(kind))}/{HonuaPathSegment.Escape(ns, nameof(ns))}/{HonuaPathSegment.Escape(name, nameof(name))}";
        using var response = await _http.GetAsync(CreateRequestUri(url), cancellationToken).ConfigureAwait(false);
        var body = await BoundedHttpContentReader.ReadResponseStringAsync(response, cancellationToken).ConfigureAwait(false);
        await AdminHttpHelper.EnsureSuccessAsync(response, body, "Request failed").ConfigureAwait(false);
        AdminHttpHelper.EnsureEnvelopeSucceeded(response, body);

        var envelope = JsonSerializer.Deserialize(body, HonuaAdminJsonContext.Default.ApiResponseMetadataResource);
        var resource = envelope?.Data ?? throw new HonuaAdminOperationException("Server returned null metadata resource.", "GetMetadataResource");

        return (resource, GetETag(response));
    }

    /// <summary>Creates a metadata resource.</summary>
    public async Task<MetadataResource> CreateMetadataResourceAsync(MetadataResource resource, CancellationToken cancellationToken = default)
        => (await CreateMetadataResourceWithResponseAsync(resource, cancellationToken).ConfigureAwait(false)).Resource;

    /// <summary>Creates a metadata resource and returns it with the response ETag.</summary>
    public Task<MetadataResourceResponse> CreateMetadataResourceWithResponseAsync(MetadataResource resource, CancellationToken cancellationToken = default)
        => SendMetadataResourceAsync(
            $"{ApiPrefix}/metadata/resources",
            HttpMethod.Post,
            resource,
            ifMatch: null,
            operation: "CreateMetadataResource",
            cancellationToken);
}
