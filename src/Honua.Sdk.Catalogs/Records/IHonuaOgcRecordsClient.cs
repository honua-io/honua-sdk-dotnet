// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Text.Json;
using Honua.Sdk.Catalogs.Records.Models;

namespace Honua.Sdk.Catalogs.Records;

/// <summary>
/// Client interface for the Honua OGC API Records public catalog API.
/// </summary>
public interface IHonuaOgcRecordsClient
{
    /// <summary>
    /// Gets the Records landing page with service metadata and navigation links.
    /// </summary>
    Task<OgcRecordsLandingPage> GetLandingPageAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets the conformance declaration listing supported Records standards.
    /// </summary>
    Task<OgcRecordsConformance> GetConformanceAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Lists available record collections.
    /// </summary>
    Task<IReadOnlyList<OgcRecordsCollection>> ListCollectionsAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets one record collection by identifier.
    /// </summary>
    Task<OgcRecordsCollection> GetCollectionAsync(string collectionId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets one page of metadata records from a collection.
    /// </summary>
    Task<OgcRecordCollection> GetRecordsAsync(
        string collectionId,
        OgcRecordsQuery? query = null,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Searches metadata records from a collection. This is an alias for
    /// <see cref="GetRecordsAsync"/> using Records search terminology.
    /// </summary>
    Task<OgcRecordCollection> SearchAsync(
        string collectionId,
        OgcRecordsQuery? query = null,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets one metadata record by identifier.
    /// </summary>
    Task<OgcRecord> GetRecordAsync(string collectionId, string recordId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets records with automatic next-link pagination.
    /// </summary>
    IAsyncEnumerable<OgcRecordCollection> GetRecordsPagesAsync(
        string collectionId,
        OgcRecordsQuery? query = null,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets one page of metadata records as raw JSON for contract fields not
    /// yet promoted to typed SDK properties.
    /// </summary>
    Task<JsonDocument> GetRecordsJsonAsync(
        string collectionId,
        OgcRecordsQuery? query = null,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets one metadata record as raw JSON for contract fields not yet promoted
    /// to typed SDK properties.
    /// </summary>
    Task<JsonDocument> GetRecordJsonAsync(string collectionId, string recordId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets the raw HTTP response for a records query. The caller is
    /// responsible for disposing the response.
    /// </summary>
    Task<HttpResponseMessage> GetRecordsRawAsync(
        string collectionId,
        OgcRecordsQuery? query = null,
        CancellationToken cancellationToken = default);
}
