// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Globalization;
using System.Text.Json.Serialization.Metadata;
using Honua.Sdk.Abstractions;
using Honua.Sdk.Abstractions.Http;
using Honua.Sdk.OgcFeatures.Internal;
using Honua.Sdk.OgcFeatures.SensorThings.Models;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Honua.Sdk.OgcFeatures.SensorThings;

/// <summary>AOT-safe HTTP client for OGC SensorThings API v1.1 read endpoints.</summary>
public sealed partial class HonuaSensorThingsClient : IHonuaSensorThingsClient
{
    private readonly HttpClient _http;
    private readonly HonuaSensorThingsClientOptions _options;
    private readonly string _basePath;

    /// <summary>Initializes a new <see cref="HonuaSensorThingsClient"/> using DI-managed <see cref="HttpClient"/> and options.</summary>
    [ActivatorUtilitiesConstructor]
    public HonuaSensorThingsClient(HttpClient httpClient, IOptions<HonuaSensorThingsClientOptions> options)
        : this(httpClient, (options ?? throw new ArgumentNullException(nameof(options))).Value)
    {
    }

    /// <summary>Initializes a new <see cref="HonuaSensorThingsClient"/> with an <see cref="HttpClient"/> and optional configuration.</summary>
    public HonuaSensorThingsClient(HttpClient httpClient, HonuaSensorThingsClientOptions? options = null)
    {
        _http = httpClient ?? throw new ArgumentNullException(nameof(httpClient));
        _options = options ?? new HonuaSensorThingsClientOptions();
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(_options.MaxResponseBytes, nameof(options));
        _basePath = OgcClassicClientHelpers.NormalizeBasePath(_options.BasePath);
    }

    private readonly record struct JsonRequest<T>(string Path, JsonTypeInfo<T> TypeInfo, string Label);

    /// <summary>Retrieves the STA v1.1 service document.</summary>
    public Task<StaServiceDocument> GetServiceDocumentAsync(CancellationToken cancellationToken = default)
        => GetJsonAsync(
            new JsonRequest<StaServiceDocument>(
                _basePath.Length == 0 ? "/" : _basePath,
                SensorThingsJsonContext.Default.StaServiceDocument,
                "service document"),
            cancellationToken);

    /// <summary>Lists <c>Things</c> entities.</summary>
    public Task<StaEntitySet<StaThing>> GetThingsAsync(StaQueryOptions? query = null, CancellationToken cancellationToken = default)
        => GetJsonAsync(
            new JsonRequest<StaEntitySet<StaThing>>(
                AppendQuery($"{_basePath}/Things", query),
                SensorThingsJsonContext.Default.StaEntitySetStaThing,
                "Things"),
            cancellationToken);

    /// <summary>Retrieves a single <c>Thing</c> entity by id.</summary>
    public Task<StaThing> GetThingAsync(long id, CancellationToken cancellationToken = default)
        => GetByIdAsync("Things", id, SensorThingsJsonContext.Default.StaThing, cancellationToken);

    /// <summary>Lists <c>Sensors</c> entities.</summary>
    public Task<StaEntitySet<StaSensor>> GetSensorsAsync(StaQueryOptions? query = null, CancellationToken cancellationToken = default)
        => GetJsonAsync(
            new JsonRequest<StaEntitySet<StaSensor>>(
                AppendQuery($"{_basePath}/Sensors", query),
                SensorThingsJsonContext.Default.StaEntitySetStaSensor,
                "Sensors"),
            cancellationToken);

    /// <summary>Retrieves a single <c>Sensor</c> entity by id.</summary>
    public Task<StaSensor> GetSensorAsync(long id, CancellationToken cancellationToken = default)
        => GetByIdAsync("Sensors", id, SensorThingsJsonContext.Default.StaSensor, cancellationToken);

    /// <summary>Lists <c>ObservedProperties</c> entities.</summary>
    public Task<StaEntitySet<StaObservedProperty>> GetObservedPropertiesAsync(StaQueryOptions? query = null, CancellationToken cancellationToken = default)
        => GetJsonAsync(
            new JsonRequest<StaEntitySet<StaObservedProperty>>(
                AppendQuery($"{_basePath}/ObservedProperties", query),
                SensorThingsJsonContext.Default.StaEntitySetStaObservedProperty,
                "ObservedProperties"),
            cancellationToken);

    /// <summary>Retrieves a single <c>ObservedProperty</c> entity by id.</summary>
    public Task<StaObservedProperty> GetObservedPropertyAsync(long id, CancellationToken cancellationToken = default)
        => GetByIdAsync("ObservedProperties", id, SensorThingsJsonContext.Default.StaObservedProperty, cancellationToken);

    /// <summary>Lists <c>Datastreams</c> entities.</summary>
    public Task<StaEntitySet<StaDatastream>> GetDatastreamsAsync(StaQueryOptions? query = null, CancellationToken cancellationToken = default)
        => GetJsonAsync(
            new JsonRequest<StaEntitySet<StaDatastream>>(
                AppendQuery($"{_basePath}/Datastreams", query),
                SensorThingsJsonContext.Default.StaEntitySetStaDatastream,
                "Datastreams"),
            cancellationToken);

    /// <summary>Retrieves a single <c>Datastream</c> entity by id.</summary>
    public Task<StaDatastream> GetDatastreamAsync(long id, CancellationToken cancellationToken = default)
        => GetByIdAsync("Datastreams", id, SensorThingsJsonContext.Default.StaDatastream, cancellationToken);

    /// <summary>Lists <c>Observations</c> entities.</summary>
    public Task<StaEntitySet<StaObservation>> GetObservationsAsync(StaQueryOptions? query = null, CancellationToken cancellationToken = default)
        => GetJsonAsync(
            new JsonRequest<StaEntitySet<StaObservation>>(
                AppendQuery($"{_basePath}/Observations", query),
                SensorThingsJsonContext.Default.StaEntitySetStaObservation,
                "Observations"),
            cancellationToken);

    /// <summary>Retrieves a single <c>Observation</c> entity by id.</summary>
    public Task<StaObservation> GetObservationAsync(long id, CancellationToken cancellationToken = default)
        => GetByIdAsync("Observations", id, SensorThingsJsonContext.Default.StaObservation, cancellationToken);

    /// <summary>Lists <c>Observations</c> belonging to a specific <c>Datastream</c>.</summary>
    public Task<StaEntitySet<StaObservation>> GetDatastreamObservationsAsync(
        long datastreamId,
        StaQueryOptions? query = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(datastreamId);
        return GetJsonAsync(
            new JsonRequest<StaEntitySet<StaObservation>>(
                AppendQuery($"{_basePath}/Datastreams({datastreamId.ToString(CultureInfo.InvariantCulture)})/Observations", query),
                SensorThingsJsonContext.Default.StaEntitySetStaObservation,
                "Datastream Observations"),
            cancellationToken);
    }

    private Task<T> GetByIdAsync<T>(string entitySet, long id, JsonTypeInfo<T> typeInfo, CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(id);
        return GetJsonAsync(
            new JsonRequest<T>(
                $"{_basePath}/{entitySet}({id.ToString(CultureInfo.InvariantCulture)})",
                typeInfo,
                entitySet),
            cancellationToken);
    }

    private async Task<T> GetJsonAsync<T>(JsonRequest<T> request, CancellationToken cancellationToken)
    {
        using var httpRequest = new HttpRequestMessage(HttpMethod.Get, new Uri(request.Path, UriKind.Relative));
        httpRequest.Headers.Accept.ParseAdd("application/json");
        using var response = await _http.SendOrFailAsync(httpRequest, cancellationToken).ConfigureAwait(false);
        var read = await BoundedHttpContentReader
            .TryReadStringAsync(response.Content, _options.MaxResponseBytes, cancellationToken)
            .ConfigureAwait(false);
        if (read.Exceeded)
        {
            throw new HonuaHttpException(
                $"SensorThings response exceeded maximum allowed size of {_options.MaxResponseBytes} bytes.",
                HonuaHttpFailure.ResponseTooLarge(response));
        }

        var body = read.Text ?? string.Empty;
        HttpProblemResponse.EnsureSuccess(response, body, "SensorThings API request failed");
        return HonuaResponseReader.Default.Read(body, request.TypeInfo, $"SensorThings {request.Label} response");
    }

    private static string AppendQuery(string path, StaQueryOptions? query)
    {
        if (query is null)
        {
            return path;
        }

        var parts = new List<string>();
        OgcClassicClientHelpers.AddQueryParamIfValue(parts, "$filter", query.Filter);
        OgcClassicClientHelpers.AddQueryParamIfValue(parts, "$orderby", query.OrderBy);
        OgcClassicClientHelpers.AddQueryParamIfValue(parts, "$select", query.Select);
        OgcClassicClientHelpers.AddQueryParamIfValue(parts, "$expand", query.Expand);
        if (query.Top is { } top)
        {
            ArgumentOutOfRangeException.ThrowIfNegative(top, nameof(query));
            parts.Add($"$top={top.ToString(CultureInfo.InvariantCulture)}");
        }

        if (query.Skip is { } skip)
        {
            ArgumentOutOfRangeException.ThrowIfNegative(skip, nameof(query));
            parts.Add($"$skip={skip.ToString(CultureInfo.InvariantCulture)}");
        }

        if (query.Count is { } count)
        {
            parts.Add($"$count={(count ? "true" : "false")}");
        }

        return parts.Count == 0 ? path : $"{path}?{string.Join('&', parts)}";
    }
}
