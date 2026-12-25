// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Honua.Sdk.Abstractions.Features;
using Honua.Sdk.Abstractions.Http;
using Honua.Sdk.GeoServices;
using Honua.Sdk.GeoServices.FeatureServer.Exceptions;
using Honua.Sdk.GeoServices.FeatureServer.Models;
using Honua.Sdk.Geometry.Vector;

namespace Honua.Sdk.GeoServices.FeatureServer;

/// <summary>HTTP client implementation for the Honua FeatureServer (GeoServices) read, query, edit, and attachment API.</summary>
public sealed partial class HonuaFeatureServerClient :
    IHonuaFeatureServerClient,
    IHonuaFeatureServerEditClient,
    IHonuaFeatureQueryClient,
    IHonuaIdempotentFeatureEditClient,
    IHonuaFeatureDescriptorClient,
    IHonuaFeatureAttachmentClient
{
    private const int PostFallbackThreshold = 2000;

    private static readonly FeatureEditCapabilities ProviderEditCapabilities = new()
    {
        SupportsAdds = true,
        SupportsUpdates = true,
        SupportsDeletes = true,
        SupportsRollbackOnFailure = true,
        SupportsVersionedEditSessions = true,
        NativeSurface = "GeoServices FeatureServer applyEdits"
    };

    private static readonly FeatureAttachmentCapabilities ProviderAttachmentCapabilities = new()
    {
        SupportsList = true,
        SupportsDownload = true,
        SupportsAdd = true,
        SupportsUpdate = true,
        SupportsDelete = true,
        NativeSurface = "GeoServices FeatureServer attachments"
    };

    private static readonly FeatureQueryCapabilities ProviderQueryCapabilities = new()
    {
        SupportsTimeFilter = true,
        SupportsStatistics = true,
        SupportsGroupBy = true,
        SupportsHaving = true,
        SupportsVersions = true,
        NativeSurface = "GeoServices FeatureServer query"
    };

    private readonly HttpClient _http;
    private readonly Uri? _rootAddress;
    private readonly string _servicesPath;
    private readonly string _serviceTypeSegment;
    private readonly ConcurrentDictionary<(string ServiceId, int LayerId), string> _objectIdFieldCache = new();

    /// <summary>Initializes a new instance addressing the default FeatureServer service root and response size ceiling.</summary>
    public HonuaFeatureServerClient(HttpClient httpClient)
        : this(httpClient, new HonuaFeatureServerClientOptions())
    {
    }

    /// <summary>Creates a client for an arbitrary GeoServices REST service root (path prefix, foldered service ids, FeatureServer or MapServer).</summary>
    public HonuaFeatureServerClient(HttpClient httpClient, HonuaFeatureServerClientOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(options.MaxResponseBytes, 0L, nameof(options));
        if (options.RootAddress is { IsAbsoluteUri: false })
        {
            throw new ArgumentException("HonuaFeatureServerClientOptions.RootAddress must be an absolute URI.", nameof(options));
        }

        if (!Enum.IsDefined(options.ServiceType))
        {
            throw new ArgumentException($"Unsupported GeoServices REST service type '{options.ServiceType}'.", nameof(options));
        }

        _http = httpClient;
        _rootAddress = options.RootAddress;
        _servicesPath = (options.ServicesPath ?? string.Empty).Trim('/');
        _serviceTypeSegment = options.ServiceType.ToString();
        MaxResponseBytes = options.MaxResponseBytes;
    }

    /// <summary>Largest answer that the client keeps in memory, in bytes.</summary>
    public long MaxResponseBytes { get; }

    /// <summary>Gets the provider identifier for this FeatureServer client.</summary>
    public string ProviderName => "geoservices-featureserver";

    /// <summary>Gets the provider-level edit capabilities.</summary>
    public FeatureEditCapabilities EditCapabilities => ProviderEditCapabilities;

    /// <summary>Gets the provider-level attachment capabilities.</summary>
    public FeatureAttachmentCapabilities AttachmentCapabilities => ProviderAttachmentCapabilities;

    /// <summary>Gets the provider-level query capabilities.</summary>
    public FeatureQueryCapabilities QueryCapabilities => ProviderQueryCapabilities;

    /// <inheritdoc />
    public async Task<FeatureServerFeature?> GetFeatureAsync(
        string serviceId,
        int layerId,
        long objectId,
        FeatureServerQueryParams? query = null,
        CancellationToken cancellationToken = default)
    {
        var response = await QueryAsync(
            serviceId,
            layerId,
            (query ?? new FeatureServerQueryParams()) with
            {
                ObjectIds = [objectId],
                ResultRecordCount = 1
            },
            cancellationToken).ConfigureAwait(false);

        return response.Features is { Count: > 0 } features ? features[0] : null;
    }

    /// <inheritdoc />
    public Task<FeatureServerEditResponse> AddFeaturesAsync(
        string serviceId,
        int layerId,
        IReadOnlyList<FeatureServerFeature> features,
        bool rollbackOnFailure = true,
        string? gdbVersion = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(features);
        return ApplyEditsAsync(
            serviceId,
            layerId,
            new FeatureServerEditRequest
            {
                Adds = features,
                RollbackOnFailure = rollbackOnFailure,
                GdbVersion = gdbVersion,
            },
            cancellationToken);
    }

    /// <inheritdoc />
    public Task<FeatureServerEditResponse> UpdateFeaturesAsync(
        string serviceId,
        int layerId,
        IReadOnlyList<FeatureServerFeature> features,
        bool rollbackOnFailure = true,
        string? gdbVersion = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(features);
        return ApplyEditsAsync(
            serviceId,
            layerId,
            new FeatureServerEditRequest
            {
                Updates = features,
                RollbackOnFailure = rollbackOnFailure,
                GdbVersion = gdbVersion,
            },
            cancellationToken);
    }

    /// <inheritdoc />
    public Task<FeatureServerEditResponse> DeleteFeaturesAsync(
        string serviceId,
        int layerId,
        IReadOnlyList<long> objectIds,
        bool rollbackOnFailure = true,
        string? gdbVersion = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(objectIds);
        return ApplyEditsAsync(
            serviceId,
            layerId,
            new FeatureServerEditRequest
            {
                Deletes = objectIds,
                RollbackOnFailure = rollbackOnFailure,
                GdbVersion = gdbVersion,
            },
            cancellationToken);
    }

    /// <inheritdoc />
    public async Task<VectorPayloadFeatureSet> QueryVectorAsync(
        string serviceId,
        int layerId,
        FeatureServerQueryParams query,
        VectorPayloadFormat? format = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(serviceId);
        ArgumentNullException.ThrowIfNull(query);

        var vectorFormat = format ?? FeatureServerVectorFormats.FromFeatureServerFormat(query.Format);
        var protocolFormat = FeatureServerVectorFormats.ToFeatureServerFormat(vectorFormat);

        // JSON query formats, and any JSON content type, are buffered so a GeoServices
        // HTTP 200 {"error":...} envelope is not parsed as an empty feature set. A body
        // with no error object (including {"features":[]}) still succeeds.
        using var response = await SendQueryAsync(
            serviceId,
            layerId,
            BuildQueryParams(query with { Format = protocolFormat }),
            cancellationToken).ConfigureAwait(false);

        var mediaType = response.Content.Headers.ContentType?.MediaType;
        var inspectJson = !response.IsSuccessStatusCode
            || vectorFormat is VectorPayloadFormat.GeoServicesJson or VectorPayloadFormat.GeoJson
            || IsJsonMediaType(mediaType);
        if (inspectJson)
        {
            var body = await GeoServicesHttp.ReadStringWithLimitAsync(response, MaxResponseBytes, cancellationToken).ConfigureAwait(false);
            GeoServicesHttp.EnsureSuccess(response, body);
            using var jsonStream = new MemoryStream(Encoding.UTF8.GetBytes(body));
            return await VectorPayloadReaders.ReadAsync(jsonStream, vectorFormat, cancellationToken: cancellationToken).ConfigureAwait(false);
        }

        await GeoServicesBinaryResponse
            .EnsureNoErrorAsync(response, GeoServicesErrorPolicy.Default, cancellationToken)
            .ConfigureAwait(false);
        using var stream = await GeoServicesBinaryResponse
            .ReadBytesWithLimitAsync(response, MaxResponseBytes, cancellationToken).ConfigureAwait(false);
        return await VectorPayloadReaders.ReadAsync(
            stream, vectorFormat, new VectorPayloadReadOptions { MaxPayloadBytes = MaxResponseBytes }, cancellationToken).ConfigureAwait(false);
    }

    private string ServicePath(string serviceId)
    {
        var segments = serviceId.Split('/');
        if (!AreValidServiceIdSegments(segments))
        {
            throw new ArgumentException(
                "A service id must be one or more non-empty folder/name segments without '.' or '..'.",
                nameof(serviceId));
        }

        var escapedServiceId = string.Join('/', segments.Select(segment => Honua.Sdk.Abstractions.HonuaPathSegment.Escape(segment, nameof(serviceId))));
        return _servicesPath.Length == 0
            ? $"{escapedServiceId}/{_serviceTypeSegment}"
            : $"{_servicesPath}/{escapedServiceId}/{_serviceTypeSegment}";
    }

    internal static bool AreValidServiceIdSegments(IReadOnlyList<string> segments) =>
        segments.Count > 0 &&
        segments.All(segment => !string.IsNullOrWhiteSpace(segment) && segment is not "." and not "..");
}
