// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Text.Json;
using Honua.Sdk.GeoServices.Portal.Models;

namespace Honua.Sdk.GeoServices.Portal;

/// <summary>Typed client interface for a Honua <c>/sharing/rest</c> Portal facade.</summary>
public interface IHonuaPortalClient
{
    /// <summary>Normalized Honua root and <c>/sharing/rest</c> addresses for this client.</summary>
    PortalAddress Address { get; }

    /// <summary>Currently held Portal token, or <see langword="null"/> when unauthenticated.</summary>
    string? CurrentToken { get; }

    /// <summary>Most recent credential returned by <see cref="GenerateTokenAsync"/>, or <see langword="null"/>.</summary>
    PortalTokenCredential? CurrentCredential { get; }

    /// <summary>Sets or clears the Portal token attached to subsequent authenticated requests.</summary>
    void SetToken(string? token);

    /// <summary>Exchanges username and password at <c>POST /sharing/rest/generateToken</c>, stores the issued token, and returns the credential with <see cref="PortalTokenCredential.Expires"/> in Unix milliseconds.</summary>
    Task<PortalTokenCredential> GenerateTokenAsync(
        PortalGenerateTokenRequest request,
        CancellationToken cancellationToken = default);

    /// <summary>Fetches Portal discovery and authentication metadata from <c>GET /sharing/rest/info</c>.</summary>
    Task<PortalInfo> GetInfoAsync(CancellationToken cancellationToken = default);

    /// <summary>Fetches Portal identity and caller details from <c>GET /sharing/rest/portals/self</c>.</summary>
    Task<PortalSelf> GetPortalSelfAsync(string? token = null, CancellationToken cancellationToken = default);

    /// <summary>Fetches a single page of sharing entries from <c>GET /sharing/rest/search</c>.</summary>
    Task<PortalSearchResponse> SearchAsync(
        PortalSearchRequest? request = null,
        CancellationToken cancellationToken = default);

    /// <summary>Iterates paged <c>GET /sharing/rest/search</c> responses until the server signals <c>nextStart = -1</c>.</summary>
    IAsyncEnumerable<PortalSearchResponse> SearchPagesAsync(
        PortalSearchRequest? request = null,
        CancellationToken cancellationToken = default);

    /// <summary>Fetches a single sharing entry by identifier from <c>GET /sharing/rest/content/items/{id}</c>.</summary>
    Task<PortalSharingItem> GetItemAsync(
        string itemId,
        string? token = null,
        CancellationToken cancellationToken = default);

    /// <summary>Fetches the raw JSON data document from <c>GET /sharing/rest/content/items/{id}/data</c>; the caller owns and must dispose the returned document.</summary>
    Task<JsonDocument> GetItemDataAsync(
        string itemId,
        string? token = null,
        CancellationToken cancellationToken = default);

    /// <summary>Parses a Feature Service entry URL into its normalized GeoServices FeatureServer target.</summary>
    PortalFeatureServiceResolution ResolveFeatureService(PortalSharingItem item);

    /// <summary>Opens a resolved Feature Service entry as an authenticated <see cref="PortalFeatureServiceHandle"/> carrying the Portal token.</summary>
    PortalFeatureServiceHandle OpenFeatureService(
        PortalSharingItem item,
        PortalFeatureServiceOpenOptions? options = null);

    /// <summary>Fetches an entry by identifier and opens its Feature Service URL as an authenticated <see cref="PortalFeatureServiceHandle"/> carrying the Portal token.</summary>
    Task<PortalFeatureServiceHandle> OpenFeatureServiceAsync(
        string itemId,
        PortalFeatureServiceOpenOptions? options = null,
        CancellationToken cancellationToken = default);
}
