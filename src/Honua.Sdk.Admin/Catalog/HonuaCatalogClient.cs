// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using Honua.Sdk.Admin.Models;
using Honua.Sdk.Abstractions.Http;

namespace Honua.Sdk.Admin.Catalog;

/// <summary>HTTP client implementation for Honua portal and catalog discovery.</summary>
public sealed partial class HonuaCatalogClient : IHonuaCatalogClient
{
    private const string ApiPrefix = "/api/v1/admin";
    private const string FeatureServerProtocol = "FeatureServer";

    private readonly HonuaRestTransport _admin;
    private readonly HonuaRestTransport _featureServer;
    private readonly HonuaAdminClient _published;

    /// <summary>Initializes a new instance of the <see cref="HonuaCatalogClient"/> class.</summary>
    public HonuaCatalogClient(HttpClient httpClient)
    {
        _admin = new HonuaRestTransport(
            httpClient, static (response, body) => AdminHttpHelper.EnsureSuccess(response, body, "Catalog request failed"));
        _published = new HonuaAdminClient(httpClient);
        _featureServer = new HonuaRestTransport(
            httpClient, static (response, body) => AdminHttpHelper.EnsureGeoServicesSuccess(response, body, "Catalog request failed"));
    }

    /// <inheritdoc />
    public async Task<CatalogSearchResult> SearchAsync(CatalogQueryOptions? options = null, CancellationToken cancellationToken = default)
    {
        var normalizedOptions = NormalizeOptions(options);
        var serviceLoad = await LoadServicesAsync(nameQuery: null, cancellationToken).ConfigureAwait(false);
        var services = serviceLoad.Services;

        if (CanPageLayersFromSummaries(normalizedOptions))
        {
            return await SearchLayerPageFromSummariesAsync(serviceLoad, normalizedOptions, cancellationToken)
                .ConfigureAwait(false);
        }

        var items = new List<CatalogItem>();
        if (IncludesKind(normalizedOptions, CatalogItemKind.Service))
        {
            items.AddRange((await WithGeometryTypesAsync(services, normalizedOptions, cancellationToken).ConfigureAwait(false)).Select(ToItem));
        }

        if (IncludesKind(normalizedOptions, CatalogItemKind.Layer))
        {
            var layers = await LoadLayersAsync(serviceLoad, normalizedOptions, cancellationToken).ConfigureAwait(false);
            items.AddRange(layers.Select(ToItem));
        }

        return ApplySearchQuery(items, normalizedOptions);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<CatalogService>> ListServicesAsync(
        CatalogQueryOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        var normalizedOptions = NormalizeOptions(options);
        var services = (await LoadServicesAsync(nameQuery: null, cancellationToken).ConfigureAwait(false)).Services;
        services = await WithGeometryTypesAsync(services, normalizedOptions, cancellationToken).ConfigureAwait(false);
        return ApplyDetailQuery(services, WithoutKindFilter(normalizedOptions), ToItem, static item => item.Service!);
    }

    /// <inheritdoc />
    public async Task<CatalogService?> GetServiceAsync(string serviceName, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(serviceName);

        var services = (await LoadServicesAsync(
            LookupNameQuery(serviceName), cancellationToken).ConfigureAwait(false)).Services;
        return services.FirstOrDefault(service => string.Equals(service.Name, serviceName, StringComparison.OrdinalIgnoreCase));
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<CatalogLayer>> ListLayersAsync(
        CatalogQueryOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        var normalizedOptions = NormalizeOptions(options);
        var serviceLoad = await LoadServicesAsync(nameQuery: null, cancellationToken).ConfigureAwait(false);
        var layers = await LoadLayersAsync(serviceLoad, normalizedOptions, cancellationToken).ConfigureAwait(false);
        return ApplyDetailQuery(layers, WithoutKindFilter(normalizedOptions), ToItem, static item => item.Layer!);
    }

    /// <inheritdoc />
    public async Task<CatalogLayer?> GetLayerAsync(string serviceName, int layerId, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(serviceName);

        var service = (await LoadServicesAsync(LookupNameQuery(serviceName), cancellationToken).ConfigureAwait(false)).Services
            .FirstOrDefault(candidate => string.Equals(candidate.Name, serviceName, StringComparison.OrdinalIgnoreCase));
        if (service is null)
        {
            return null;
        }

        var layer = await GetFeatureServerLayerInfoOrNullAsync(serviceName, layerId, cancellationToken).ConfigureAwait(false);
        if (layer is not null)
        {
            return BuildCatalogLayer(service, layer);
        }

        return HasServiceType(service.ServiceTypes, FeatureServerProtocol)
            ? null
            : (await ListPublishedLayersAsync(service, cancellationToken).ConfigureAwait(false)).FirstOrDefault(candidate => candidate.LayerId == layerId);
    }

    private async Task<T?> GetAdminEnvelopeAsync<T>(
        string url,
        JsonTypeInfo<ApiResponse<T>> typeInfo,
        CancellationToken cancellationToken)
    {
        using var response = await _admin.GetAsync(url, cancellationToken).ConfigureAwait(false);
        var body = await _admin.ReadStringAsync(response, cancellationToken).ConfigureAwait(false);
        AdminHttpHelper.EnsureEnvelopeSucceeded(response, body);

        var envelope = AdminHttpHelper.Json.Read(body, typeInfo, "catalog response");
        return envelope is not null ? envelope.Data : default;
    }

    private async Task<T?> GetFeatureServerAsync<T>(
        string url,
        JsonTypeInfo<T> typeInfo,
        CancellationToken cancellationToken)
    {
        var body = await _featureServer.GetStringAsync(url, cancellationToken).ConfigureAwait(false);
        return AdminHttpHelper.Json.Read(body, typeInfo, "catalog response");
    }
}
