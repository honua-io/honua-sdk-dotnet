// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using Honua.Sdk.Abstractions;
using Honua.Sdk.Abstractions.Http;
using Honua.Sdk.OgcFeatures.SensorThings.Models;

namespace Honua.Sdk.OgcFeatures.SensorThings;

public sealed partial class HonuaSensorThingsClient
{
    /// <summary>Streams all <c>Things</c> pages by following same-origin <c>@iot.nextLink</c> links.</summary>
    public IAsyncEnumerable<StaThing> EnumerateThingsAsync(StaQueryOptions? query = null, CancellationToken cancellationToken = default)
        => EnumeratePagesAsync(
            new PageStart(AppendQuery($"{_basePath}/Things", query), query?.Skip ?? 0),
            SensorThingsJsonContext.Default.StaEntitySetStaThing,
            "Things",
            cancellationToken);

    /// <summary>Streams all <c>Sensors</c> pages by following same-origin <c>@iot.nextLink</c> links.</summary>
    public IAsyncEnumerable<StaSensor> EnumerateSensorsAsync(StaQueryOptions? query = null, CancellationToken cancellationToken = default)
        => EnumeratePagesAsync(
            new PageStart(AppendQuery($"{_basePath}/Sensors", query), query?.Skip ?? 0),
            SensorThingsJsonContext.Default.StaEntitySetStaSensor,
            "Sensors",
            cancellationToken);

    /// <summary>Streams all <c>ObservedProperties</c> pages by following same-origin <c>@iot.nextLink</c> links.</summary>
    public IAsyncEnumerable<StaObservedProperty> EnumerateObservedPropertiesAsync(StaQueryOptions? query = null, CancellationToken cancellationToken = default)
        => EnumeratePagesAsync(
            new PageStart(AppendQuery($"{_basePath}/ObservedProperties", query), query?.Skip ?? 0),
            SensorThingsJsonContext.Default.StaEntitySetStaObservedProperty,
            "ObservedProperties",
            cancellationToken);

    /// <summary>Streams all <c>Datastreams</c> pages by following same-origin <c>@iot.nextLink</c> links.</summary>
    public IAsyncEnumerable<StaDatastream> EnumerateDatastreamsAsync(StaQueryOptions? query = null, CancellationToken cancellationToken = default)
        => EnumeratePagesAsync(
            new PageStart(AppendQuery($"{_basePath}/Datastreams", query), query?.Skip ?? 0),
            SensorThingsJsonContext.Default.StaEntitySetStaDatastream,
            "Datastreams",
            cancellationToken);

    /// <summary>Streams all <c>Observations</c> pages by following same-origin <c>@iot.nextLink</c> links.</summary>
    public IAsyncEnumerable<StaObservation> EnumerateObservationsAsync(StaQueryOptions? query = null, CancellationToken cancellationToken = default)
        => EnumeratePagesAsync(
            new PageStart(AppendQuery($"{_basePath}/Observations", query), query?.Skip ?? 0),
            SensorThingsJsonContext.Default.StaEntitySetStaObservation,
            "Observations",
            cancellationToken);

    /// <summary>Streams all <c>Observations</c> of a <c>Datastream</c> by following same-origin <c>@iot.nextLink</c> links.</summary>
    public IAsyncEnumerable<StaObservation> EnumerateDatastreamObservationsAsync(
        long datastreamId,
        StaQueryOptions? query = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(datastreamId);
        return EnumeratePagesAsync(
            new PageStart(AppendQuery($"{_basePath}/Datastreams({datastreamId.ToString(CultureInfo.InvariantCulture)})/Observations", query), query?.Skip ?? 0),
            SensorThingsJsonContext.Default.StaEntitySetStaObservation,
            "Datastream Observations",
            cancellationToken);
    }

    /// <summary>Ingests a single observation via <c>POST /sta/v1.1/Observations</c>.</summary>
    public Task<StaObservation> CreateObservationAsync(StaObservationCreate observation, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(observation);
        return PostJsonAsync(
            $"{_basePath}/Observations",
            JsonSerializer.Serialize(observation, SensorThingsJsonContext.Default.StaObservationCreate),
            SensorThingsJsonContext.Default.StaObservation,
            cancellationToken);
    }

    /// <summary>Ingests multiple observations in a single request via <c>POST /sta/v1.1/Observations</c>.</summary>
    public Task<StaObservationBulkResult> CreateObservationsBulkAsync(StaObservationBulkCreate request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (request.Value is not { Count: > 0 })
        {
            throw new ArgumentException("At least one observation is required for bulk ingest.", nameof(request));
        }

        return PostJsonAsync(
            $"{_basePath}/Observations",
            JsonSerializer.Serialize(request, SensorThingsJsonContext.Default.StaObservationBulkCreate),
            SensorThingsJsonContext.Default.StaObservationBulkResult,
            cancellationToken);
    }

    /// <summary>Ingests a single observation into a Datastream via <c>POST /sta/v1.1/Datastreams({id})/Observations</c>.</summary>
    public Task<StaObservation> CreateDatastreamObservationAsync(
        long datastreamId,
        StaObservationCreate observation,
        CancellationToken cancellationToken = default)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(datastreamId);
        ArgumentNullException.ThrowIfNull(observation);
        return PostJsonAsync(
            $"{_basePath}/Datastreams({datastreamId.ToString(CultureInfo.InvariantCulture)})/Observations",
            JsonSerializer.Serialize(observation, SensorThingsJsonContext.Default.StaObservationCreate),
            SensorThingsJsonContext.Default.StaObservation,
            cancellationToken);
    }

    /// <summary>Creates a Datastream via <c>POST /sta/v1.1/Datastreams</c>.</summary>
    public Task<StaDatastream> CreateDatastreamAsync(StaDatastreamCreate datastream, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(datastream);
        return PostJsonAsync(
            $"{_basePath}/Datastreams",
            JsonSerializer.Serialize(datastream, SensorThingsJsonContext.Default.StaDatastreamCreate),
            SensorThingsJsonContext.Default.StaDatastream,
            cancellationToken);
    }

    private readonly record struct PageStart(string Path, int Skip);

    private async IAsyncEnumerable<T> EnumeratePagesAsync<T>(
        PageStart start,
        JsonTypeInfo<StaEntitySet<T>> typeInfo,
        string label,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var pages = LinkPager.ReadPagesAsync(
            start.Path,
            async (path, ct) =>
            {
                var page = await GetJsonAsync(new JsonRequest<StaEntitySet<T>>(path, typeInfo, label), ct)
                    .ConfigureAwait(false);
                var nextPath = ResolveNextLink(page.NextLink);
                return new LinkedPage<StaEntitySet<T>, string>(
                    page,
                    page.Value.Count,
                    nextPath is null ? null : () => nextPath)
                {
                    ExpectedRows = page.Count is { } count ? Math.Max(0, count - start.Skip) : null,
                };
            },
            maxPages: null,
            cancellationToken);

        await foreach (var page in pages.ConfigureAwait(false))
        {
            foreach (var item in page.Value)
            {
                yield return item;
            }
        }
    }

    private string? ResolveNextLink(string? nextLink)
    {
        if (string.IsNullOrWhiteSpace(nextLink))
        {
            return null;
        }

        if (!Uri.TryCreate(nextLink, UriKind.RelativeOrAbsolute, out var parsed))
        {
            throw new InvalidOperationException("SensorThings returned an invalid @iot.nextLink.");
        }

        if (!parsed.IsAbsoluteUri)
        {
            if (parsed.OriginalString.StartsWith("//", StringComparison.Ordinal)
                || parsed.OriginalString.Split('?', '#')[0].Contains('\\', StringComparison.Ordinal))
            {
                throw new InvalidOperationException("SensorThings @iot.nextLink must not be protocol-relative or contain backslashes.");
            }

            return parsed.OriginalString;
        }

        var baseAddress = _http.BaseAddress;
        if (baseAddress is null ||
            !string.Equals(parsed.Scheme, baseAddress.Scheme, StringComparison.OrdinalIgnoreCase) ||
            !string.Equals(parsed.Host, baseAddress.Host, StringComparison.OrdinalIgnoreCase) ||
            parsed.Port != baseAddress.Port)
        {
            throw new InvalidOperationException("SensorThings @iot.nextLink points outside the configured server origin.");
        }

        return parsed.PathAndQuery;
    }

    private async Task<TResponse> PostJsonAsync<TResponse>(
        string relativePath,
        string jsonPayload,
        JsonTypeInfo<TResponse> responseTypeInfo,
        CancellationToken cancellationToken)
    {
        using var httpRequest = new HttpRequestMessage(HttpMethod.Post, new Uri(relativePath, UriKind.Relative))
        {
            Content = new StringContent(jsonPayload, Encoding.UTF8, "application/json"),
        };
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
        return HonuaResponseReader.Default.Read(body, responseTypeInfo, "SensorThings response");
    }
}
