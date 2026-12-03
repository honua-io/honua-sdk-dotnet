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

    private readonly HttpClient _http;

    /// <summary>Initializes a new instance of the <see cref="HonuaCatalogClient"/> class.</summary>
    public HonuaCatalogClient(HttpClient httpClient)
    {
        _http = httpClient;
    }

    /// <inheritdoc />
    public async Task<CatalogSearchResult> SearchAsync(CatalogQueryOptions? options = null, CancellationToken cancellationToken = default)
    {
        var normalizedOptions = NormalizeOptions(options);
        var metadata = RequiresServiceMetadata(normalizedOptions)
            || normalizedOptions.Kinds?.Any(static kind => kind is CatalogItemKind.Group or CatalogItemKind.SourceDescriptor) == true
            ? await LoadMetadataIndexAsync(cancellationToken).ConfigureAwait(false)
            : CatalogMetadataIndex.Empty;
        var serviceLoad = await LoadServicesAsync(metadata, cancellationToken).ConfigureAwait(false);
        var services = serviceLoad.Services;

        if (CanPageLayersFromSummaries(normalizedOptions))
        {
            return await SearchLayerPageFromSummariesAsync(serviceLoad, metadata, normalizedOptions, cancellationToken)
                .ConfigureAwait(false);
        }

        var items = new List<CatalogItem>();
        if (IncludesKind(normalizedOptions, CatalogItemKind.Service))
        {
            items.AddRange(services.Select(ToItem));
        }

        if (IncludesKind(normalizedOptions, CatalogItemKind.Layer))
        {
            var layers = await LoadLayersAsync(serviceLoad, metadata, cancellationToken).ConfigureAwait(false);
            items.AddRange(layers.Select(ToItem));
        }

        if (IncludesKind(normalizedOptions, CatalogItemKind.Group))
        {
            items.AddRange(BuildGroups(metadata.Groups).Select(ToItem));
        }

        if (IncludesKind(normalizedOptions, CatalogItemKind.SourceDescriptor))
        {
            items.AddRange(BuildSourceDescriptors(metadata.SourceDescriptors).Select(ToItem));
        }

        return ApplySearchQuery(items, normalizedOptions);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<CatalogService>> ListServicesAsync(
        CatalogQueryOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        var normalizedOptions = NormalizeOptions(options);
        var metadata = RequiresServiceMetadata(normalizedOptions)
            ? await LoadMetadataIndexAsync(cancellationToken).ConfigureAwait(false)
            : CatalogMetadataIndex.Empty;
        var services = (await LoadServicesAsync(metadata, cancellationToken).ConfigureAwait(false)).Services;
        return ApplyDetailQuery(services, WithoutKindFilter(normalizedOptions), ToItem, static item => item.Service!);
    }

    /// <inheritdoc />
    public async Task<CatalogService?> GetServiceAsync(string serviceName, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(serviceName);

        var services = (await LoadServicesAsync(
            CatalogMetadataIndex.Empty, cancellationToken, LookupNameQuery(serviceName)).ConfigureAwait(false)).Services;
        return services.FirstOrDefault(service => string.Equals(service.Name, serviceName, StringComparison.OrdinalIgnoreCase));
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<CatalogLayer>> ListLayersAsync(
        CatalogQueryOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        var normalizedOptions = NormalizeOptions(options);
        var metadata = RequiresServiceMetadata(normalizedOptions)
            ? await LoadMetadataIndexAsync(cancellationToken).ConfigureAwait(false)
            : CatalogMetadataIndex.Empty;
        var serviceLoad = await LoadServicesAsync(metadata, cancellationToken).ConfigureAwait(false);
        var layers = await LoadLayersAsync(serviceLoad, metadata, cancellationToken).ConfigureAwait(false);
        return ApplyDetailQuery(layers, WithoutKindFilter(normalizedOptions), ToItem, static item => item.Layer!);
    }

    /// <inheritdoc />
    public async Task<CatalogLayer?> GetLayerAsync(string serviceName, int layerId, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(serviceName);

        var metadata = CatalogMetadataIndex.Empty;
        var service = (await LoadServicesAsync(metadata, cancellationToken, LookupNameQuery(serviceName)).ConfigureAwait(false)).Services
            .FirstOrDefault(candidate => string.Equals(candidate.Name, serviceName, StringComparison.OrdinalIgnoreCase));
        if (service is null)
        {
            return null;
        }

        var layer = await GetFeatureServerLayerInfoOrNullAsync(serviceName, layerId, cancellationToken).ConfigureAwait(false);
        return layer is null
            ? null
            : BuildCatalogLayer(service, layer, metadata);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<CatalogGroup>> ListGroupsAsync(
        CatalogQueryOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        var normalizedOptions = NormalizeOptions(options);
        var metadata = await LoadMetadataIndexAsync(cancellationToken).ConfigureAwait(false);
        var groups = BuildGroups(metadata.Groups);
        return ApplyDetailQuery(groups, WithoutKindFilter(normalizedOptions), ToItem, static item => item.Group!);
    }

    /// <inheritdoc />
    public async Task<CatalogGroup?> GetGroupAsync(string ns, string name, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(ns);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);

        var resource = await GetMetadataResourceOrNullAsync(CatalogMetadataKinds.Group, ns, name, cancellationToken).ConfigureAwait(false);
        return resource is null ? null : BuildGroup(resource);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<CatalogSourceDescriptor>> ListSourceDescriptorsAsync(
        CatalogQueryOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        var normalizedOptions = NormalizeOptions(options);
        var metadata = await LoadMetadataIndexAsync(cancellationToken).ConfigureAwait(false);
        var descriptors = BuildSourceDescriptors(metadata.SourceDescriptors);
        return ApplyDetailQuery(
            descriptors,
            WithoutKindFilter(normalizedOptions),
            ToItem,
            static item => item.SourceDescriptor!);
    }

    /// <inheritdoc />
    public async Task<CatalogSourceDescriptor?> GetSourceDescriptorAsync(string ns, string name, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(ns);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);

        var resource = await GetMetadataResourceOrNullAsync(CatalogMetadataKinds.SourceDescriptor, ns, name, cancellationToken)
            .ConfigureAwait(false);
        return resource is null ? null : TryBuildSourceDescriptor(resource);
    }

    private async Task<T?> GetAdminEnvelopeAsync<T>(
        string url,
        JsonTypeInfo<ApiResponse<T>> typeInfo,
        CancellationToken cancellationToken)
    {
        using var response = await _http.GetAsync(CreateRequestUri(url), cancellationToken).ConfigureAwait(false);
        var body = await BoundedHttpContentReader.ReadResponseStringAsync(response, cancellationToken).ConfigureAwait(false);
        await AdminHttpHelper.EnsureSuccessAsync(response, body, "Catalog request failed").ConfigureAwait(false);
        AdminHttpHelper.EnsureEnvelopeSucceeded(response, body);

        var envelope = JsonSerializer.Deserialize(body, typeInfo);
        return envelope is not null ? envelope.Data : default;
    }

    private async Task<T?> GetRawAsync<T>(
        string url,
        JsonTypeInfo<T> typeInfo,
        CancellationToken cancellationToken)
    {
        using var response = await _http.GetAsync(CreateRequestUri(url), cancellationToken).ConfigureAwait(false);
        var body = await BoundedHttpContentReader.ReadResponseStringAsync(response, cancellationToken).ConfigureAwait(false);
        await AdminHttpHelper.EnsureSuccessAsync(response, body, "Catalog request failed").ConfigureAwait(false);

        return JsonSerializer.Deserialize(body, typeInfo);
    }
}
