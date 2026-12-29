// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Globalization;
using System.Runtime.InteropServices;
using System.Text.Json;
using Honua.Sdk.Abstractions;
using Honua.Sdk.Abstractions.Http;
using Honua.Sdk.Admin.Exceptions;

namespace Honua.Sdk.Admin.Geocoding;

/// <summary>
/// HTTP client implementation for the Honua Geocoding REST API (GeoServices-compatible).
/// </summary>
public sealed class HonuaGeocodingClient : IHonuaBatchGeocodingClient
{
    private const string DefaultLocatorName = "World";
    private const int DefaultSpatialReferenceWkid = 4326;
    private const int DefaultMaxResults = 5;

    private readonly HonuaRestTransport _rest;
    private readonly string _locatorName;

    /// <summary>
    /// Initializes a new instance of the <see cref="HonuaGeocodingClient"/> class.
    /// </summary>
    public HonuaGeocodingClient(HttpClient httpClient)
        : this(httpClient, DefaultLocatorName)
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="HonuaGeocodingClient"/> class
    /// with a custom locator name.
    /// </summary>
    public HonuaGeocodingClient(HttpClient httpClient, string locatorName)
    {
        _rest = new HonuaRestTransport(
            httpClient,
            static (response, body) => AdminHttpHelper.EnsureGeoServicesSuccess(response, body, "Geocoding request failed"));
        _locatorName = locatorName;
    }

    private string ServicePath => $"/rest/services/{HonuaPathSegment.Escape(_locatorName, nameof(_locatorName))}/GeocodeServer";

    /// <inheritdoc />
    public async Task<IReadOnlyList<GeocodeResult>> ForwardGeocodeAsync(
        string address,
        ForwardGeocodeOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(address);

        var wkid = options?.SpatialReferenceWkid ?? DefaultSpatialReferenceWkid;
        var max = options?.MaxResults ?? DefaultMaxResults;

        var queryParams = new List<(string Key, string? Value)>
        {
            ("singleLine", address),
            ("maxLocations", max.ToString(CultureInfo.InvariantCulture)),
            ("outSR", wkid.ToString(CultureInfo.InvariantCulture)),
            ("f", "json"),
        };

        if (options?.MagicKey is not null)
        {
            queryParams.Add(("magicKey", options.MagicKey));
        }

        if (CountryFilter(options?.CountryCodes) is { } countryCodes)
        {
            queryParams.Add(("countryCodes", countryCodes));
        }

        AddCommonSearchParameters(
            queryParams,
            options?.Location,
            options?.SearchExtent,
            options?.Categories,
            options?.OutFields);

        var url = $"{ServicePath}/findAddressCandidates{BuildQuery(queryParams)}";

        var body = await _rest.GetStringAsync(url, cancellationToken).ConfigureAwait(false);

        var result = AdminHttpHelper.Json.Read(body, GeocodingJsonContext.Default.GeoServicesFindAddressCandidatesResponse, "geocoding response");
        if (result?.Candidates is null or { Count: 0 })
        {
            return [];
        }

        // Skip candidates without a location rather than emitting (0, 0) "Null Island":
        // GeocodeResult exposes non-nullable coordinates, so a missing location would otherwise
        // surface as a false match at the equator/prime-meridian intersection.
        return result.Candidates
            .Where(c => c.Location is not null)
            .Select(c => new GeocodeResult(
                Address: c.Address,
                Latitude: c.Location!.Y,
                Longitude: c.Location!.X,
                Score: c.Score,
                Attributes: FlattenAttributes(c.Attributes)
            )).ToList().AsReadOnly();
    }

    /// <inheritdoc />
    public async Task<ReverseGeocodeResult?> ReverseGeocodeAsync(
        double latitude,
        double longitude,
        ReverseGeocodeOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        if (!double.IsFinite(latitude))
        {
            throw new ArgumentOutOfRangeException(nameof(latitude), latitude, "Latitude must be finite.");
        }

        if (!double.IsFinite(longitude))
        {
            throw new ArgumentOutOfRangeException(nameof(longitude), longitude, "Longitude must be finite.");
        }
        var wkid = options?.SpatialReferenceWkid ?? DefaultSpatialReferenceWkid;

        // GeoServices reverseGeocode expects location as x,y (longitude,latitude)
        var locationValue = string.Format(
            CultureInfo.InvariantCulture,
            "{0},{1}",
            longitude,
            latitude);

        var url = $"{ServicePath}/reverseGeocode{BuildQuery(
            ("location", locationValue),
            ("outSR", wkid.ToString(CultureInfo.InvariantCulture)),
            ("f", "json"))}";

        string body;
        try
        {
            body = await _rest.GetStringAsync(url, cancellationToken).ConfigureAwait(false);
        }
        catch (HonuaAdminApiException exception) when (exception.FailureKind == HonuaFailureKind.NotFound)
        {
            // The server answers the same way for a place without an address and for a missing locator.
            await _rest.GetStringAsync($"{ServicePath}?f=json", cancellationToken).ConfigureAwait(false);
            return null;
        }

        var result = AdminHttpHelper.Json.Read(body, GeocodingJsonContext.Default.GeoServicesReverseGeocodeResponse, "geocoding response");
        if (result?.Address is null || result.Location is null)
        {
            return null;
        }

        return new ReverseGeocodeResult(
            Address: result.Address.MatchAddr,
            Latitude: result.Location.Y,
            Longitude: result.Location.X,
            Attributes: ReadAddressAttributes(body));
    }

    private static Dictionary<string, string?> ReadAddressAttributes(string body)
    {
        var attributes = new Dictionary<string, string?>();
        using var document = JsonDocument.Parse(body);
        if (document.RootElement.TryGetProperty("address", out var address))
        {
            foreach (var property in address.EnumerateObject())
            {
                attributes[property.Name] = property.Value.ValueKind == JsonValueKind.Null ? null : property.Value.ToString();
            }
        }

        return attributes;
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<GeocodeSuggestion>> SuggestAsync(
        string text,
        SuggestOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(text);

        var max = options?.MaxResults ?? DefaultMaxResults;

        var queryParams = new List<(string Key, string? Value)>
        {
            ("text", text),
            ("maxSuggestions", max.ToString(CultureInfo.InvariantCulture)),
            ("f", "json"),
        };

        if (CountryFilter(options?.CountryCodes) is { } countryCodes)
        {
            queryParams.Add(("countryCodes", countryCodes));
        }

        AddCommonSearchParameters(
            queryParams,
            options?.Location,
            options?.SearchExtent,
            options?.Categories,
            outFields: null);

        var url = $"{ServicePath}/suggest{BuildQuery(queryParams)}";

        var body = await _rest.GetStringAsync(url, cancellationToken).ConfigureAwait(false);

        var result = AdminHttpHelper.Json.Read(body, GeocodingJsonContext.Default.GeoServicesSuggestResponse, "geocoding response");
        if (result?.Suggestions is null or { Count: 0 })
        {
            return [];
        }

        return result.Suggestions.Select(s => new GeocodeSuggestion(
            Text: s.Text,
            MagicKey: s.MagicKey,
            IsCollection: s.IsCollection
        )).ToList().AsReadOnly();
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<GeocodeResult?>> BatchGeocodeAsync(
        IReadOnlyList<string> addresses,
        BatchGeocodeOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        var detailedResults = await BatchGeocodeDetailedAsync(addresses, options, cancellationToken).ConfigureAwait(false);
        return [.. detailedResults.Select(result => result.Result)];
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<BatchGeocodeResult>> BatchGeocodeDetailedAsync(
        IReadOnlyList<string> addresses,
        BatchGeocodeOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(addresses);
        if (addresses.Count == 0)
        {
            return [];
        }

        var payload = CreateBatchRequest(addresses);
        var queryParams = new List<KeyValuePair<string, string>>
        {
            new(
                "addresses",
                JsonSerializer.Serialize(payload, GeocodingJsonContext.Default.GeoServicesBatchGeocodeRequest)),
            new("f", "json"),
        };

        var wkid = options?.SpatialReferenceWkid ?? DefaultSpatialReferenceWkid;
        queryParams.Add(new KeyValuePair<string, string>("outSR", wkid.ToString(CultureInfo.InvariantCulture)));

        if (CountryFilter(options?.CountryCodes) is { } countryCodes)
        {
            queryParams.Add(new KeyValuePair<string, string>("countryCodes", countryCodes));
        }

        if (options?.SearchExtent is { } searchExtent)
        {
            queryParams.Add(new KeyValuePair<string, string>("searchExtent", FormatExtent(searchExtent)));
        }

        if (JoinCsv(options?.Categories) is { } category)
        {
            queryParams.Add(new KeyValuePair<string, string>("category", category));
        }

        if (JoinCsv(options?.OutFields) is { } outFields)
        {
            queryParams.Add(new KeyValuePair<string, string>("outFields", outFields));
        }

        using var request = new HttpRequestMessage(
            HttpMethod.Post,
            new Uri($"{ServicePath}/geocodeAddresses", UriKind.Relative))
        {
            Content = new FormUrlEncodedContent(queryParams)
        };
        request.MarkRead();

        var (body, _) = await _rest.SendForDocumentAsync(request, cancellationToken).ConfigureAwait(false);

        var result = AdminHttpHelper.Json.Read(body, GeocodingJsonContext.Default.GeoServicesBatchGeocodeResponse, "geocoding response");
        return new BatchGeocodeReply(addresses, body).Read(result?.Locations ?? []);
    }

    // ── Helpers ──────────────────────────────────────────────────────────

    internal static Dictionary<string, string?> FlattenAttributes(Dictionary<string, object?>? attributes)
    {
        if (attributes is null or { Count: 0 })
        {
            return new Dictionary<string, string?>();
        }

        var result = new Dictionary<string, string?>(attributes.Count);
        foreach (var (key, value) in attributes)
        {
            result[key] = value switch
            {
                null => null,
                JsonElement je => je.ValueKind == JsonValueKind.Null ? null : je.ToString(),
                _ => value.ToString(),
            };
        }

        return result;
    }

    private static void AddCommonSearchParameters(
        List<(string Key, string? Value)> queryParams,
        GeocodePoint? location,
        GeocodeExtent? searchExtent,
        IReadOnlyList<string>? categories,
        IReadOnlyList<string>? outFields)
    {
        if (location is not null)
        {
            queryParams.Add(("location", FormatPoint(location)));
        }

        if (searchExtent is not null)
        {
            queryParams.Add(("searchExtent", FormatExtent(searchExtent)));
        }

        if (JoinCsv(categories) is { } category)
        {
            queryParams.Add(("category", category));
        }

        if (JoinCsv(outFields) is { } fields)
        {
            queryParams.Add(("outFields", fields));
        }
    }

    private static string? CountryFilter(IReadOnlyList<string>? codes)
    {
        foreach (var code in codes ?? [])
        {
            if (code is not [var first, var second] || !char.IsAsciiLetter(first) || !char.IsAsciiLetter(second))
            {
                throw new ArgumentException($"'{code}' is not a two-letter ISO 3166-1 country code.", nameof(codes));
            }
        }

        return codes is { Count: > 0 } ? string.Join(',', codes) : null;
    }

    private static string? JoinCsv(IReadOnlyList<string>? values)
    {
        if (values is null || values.Count == 0)
        {
            return null;
        }

        var normalized = values
            .Where(value => !string.IsNullOrWhiteSpace(value))
            .Select(value => value.Trim())
            .ToArray();
        return normalized.Length == 0 ? null : string.Join(",", normalized);
    }

    private static string FormatPoint(GeocodePoint point)
    {
        if (!double.IsFinite(point.X) || !double.IsFinite(point.Y))
        {
            throw new ArgumentOutOfRangeException(nameof(point), "Point coordinates must be finite.");
        }

        if (!point.SpatialReferenceWkid.HasValue)
        {
            return string.Format(CultureInfo.InvariantCulture, "{0},{1}", point.X, point.Y);
        }

        var requestPoint = new GeoServicesRequestPoint
        {
            X = point.X,
            Y = point.Y,
            SpatialReference = new GeoServicesRequestSpatialReference { Wkid = point.SpatialReferenceWkid.Value }
        };
        return JsonSerializer.Serialize(requestPoint, GeocodingJsonContext.Default.GeoServicesRequestPoint);
    }

    private static string FormatExtent(GeocodeExtent extent)
    {
        if (!double.IsFinite(extent.XMin) || !double.IsFinite(extent.YMin) ||
            !double.IsFinite(extent.XMax) || !double.IsFinite(extent.YMax))
        {
            throw new ArgumentOutOfRangeException(nameof(extent), "Extent coordinates must be finite.");
        }

        if (!extent.SpatialReferenceWkid.HasValue)
        {
            return string.Format(
                CultureInfo.InvariantCulture,
                "{0},{1},{2},{3}",
                extent.XMin,
                extent.YMin,
                extent.XMax,
                extent.YMax);
        }

        var requestExtent = new GeoServicesRequestExtent
        {
            XMin = extent.XMin,
            YMin = extent.YMin,
            XMax = extent.XMax,
            YMax = extent.YMax,
            SpatialReference = new GeoServicesRequestSpatialReference { Wkid = extent.SpatialReferenceWkid.Value }
        };
        return JsonSerializer.Serialize(requestExtent, GeocodingJsonContext.Default.GeoServicesRequestExtent);
    }

    private static GeoServicesBatchGeocodeRequest CreateBatchRequest(IReadOnlyList<string> addresses)
    {
        var request = new GeoServicesBatchGeocodeRequest();
        for (var index = 0; index < addresses.Count; index++)
        {
            var address = addresses[index];
            if (address is null)
            {
                throw new ArgumentException("Batch geocode addresses cannot contain null values.", nameof(addresses));
            }

            request.Records.Add(new GeoServicesBatchAddressRecord
            {
                Attributes = new Dictionary<string, object?>(StringComparer.Ordinal)
                {
                    ["OBJECTID"] = index + 1,
                    ["SingleLine"] = address
                }
            });
        }

        return request;
    }

    private static string BuildQuery(params ReadOnlySpan<(string Key, string? Value)> parameters)
        => AdminQueryString.Format(parameters);

    private static string BuildQuery(List<(string Key, string? Value)> parameters)
        => AdminQueryString.Format(CollectionsMarshal.AsSpan(parameters));
}
