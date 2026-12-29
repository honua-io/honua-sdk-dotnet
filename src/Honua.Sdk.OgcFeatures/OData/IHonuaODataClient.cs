// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.OgcFeatures.OData.Models;

namespace Honua.Sdk.OgcFeatures.OData;

/// <summary>Client interface for OData v4 service discovery, queries, delta tracking, and CRUD operations.</summary>
public interface IHonuaODataClient
{
    /// <summary>Retrieves the OData v4 service document listing available entity sets.</summary>
    Task<ODataServiceDocument> GetServiceDocumentAsync(CancellationToken cancellationToken = default);

    /// <summary>Retrieves the OData v4 CSDL EDMX metadata XML document.</summary>
    Task<string> GetMetadataAsync(CancellationToken cancellationToken = default);

    /// <summary>Queries a single page of entities from an OData entity set.</summary>
    Task<ODataEntityPage> QueryEntitiesAsync(
        string entitySet,
        ODataQueryOptions? query = null,
        CancellationToken cancellationToken = default);

    /// <summary>Fetches the next page of entities from an <c>@odata.nextLink</c> URI. The page must have the <c>OutputCrs</c> of <paramref name="query"/>, the options of the first page.</summary>
    Task<ODataEntityPage> QueryNextPageAsync(
        Uri nextLink,
        ODataQueryOptions? query = null,
        CancellationToken cancellationToken = default);

    /// <summary>Streams all entity pages for a query by following same-origin <c>@odata.nextLink</c> cursors.</summary>
    IAsyncEnumerable<ODataEntityPage> QueryPagesAsync(
        string entitySet,
        ODataQueryOptions? query = null,
        CancellationToken cancellationToken = default);

    /// <summary>Retrieves the raw matching entity count from <c>/$count</c>.</summary>
    Task<long> GetCountAsync(
        string entitySet,
        ODataQueryOptions? query = null,
        CancellationToken cancellationToken = default);

    /// <summary>Retrieves a single entity by key predicate.</summary>
    Task<ODataEntityResult> GetEntityAsync(
        ODataEntityKey key,
        ODataQueryOptions? query = null,
        CancellationToken cancellationToken = default);

    /// <summary>Requests a change-tracked baseline or delta feed page for an entity set.</summary>
    Task<ODataDeltaPage> GetDeltaAsync(
        string entitySet,
        ODataQueryOptions? query = null,
        CancellationToken cancellationToken = default);

    /// <summary>Polls or continues a delta feed using a server-issued <c>@odata.deltaLink</c> or <c>@odata.nextLink</c>.</summary>
    Task<ODataDeltaPage> GetDeltaByLinkAsync(
        Uri deltaLink,
        ODataQueryOptions? query = null,
        CancellationToken cancellationToken = default);

    /// <summary>Creates a new entity in the specified entity set via HTTP POST.</summary>
    Task<ODataEntityResult> CreateEntityAsync(
        string entitySet,
        ODataEntityWriteRequest request,
        CancellationToken cancellationToken = default);

    /// <summary>Replaces an existing entity via HTTP PUT.</summary>
    Task<ODataEntityResult> UpdateEntityAsync(
        ODataEntityKey key,
        ODataEntityWriteRequest request,
        CancellationToken cancellationToken = default);

    /// <summary>Partially updates an existing entity via HTTP PATCH.</summary>
    Task<ODataEntityResult> PatchEntityAsync(
        ODataEntityKey key,
        ODataEntityWriteRequest request,
        CancellationToken cancellationToken = default);

    /// <summary>Deletes an existing entity via HTTP DELETE.</summary>
    Task DeleteEntityAsync(
        ODataEntityKey key,
        ODataWriteOptions? options = null,
        CancellationToken cancellationToken = default);
}
