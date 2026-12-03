// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Text.Json.Serialization;

namespace Honua.Sdk.Admin.Geocoding;

// ── SDK-facing models (provider-agnostic) ────────────────────────────────

/// <summary>
/// A single geocode result returned from a forward geocode operation.
/// </summary>
public sealed record GeocodeResult(
    string Address,
    double Latitude,
    double Longitude,
    double Score,
    IReadOnlyDictionary<string, string?> Attributes);

/// <summary>
/// The result of a reverse geocode operation.
/// </summary>
public sealed record ReverseGeocodeResult(
    string Address,
    double Latitude,
    double Longitude,
    IReadOnlyDictionary<string, string?> Attributes);

/// <summary>
/// A suggestion returned from the suggest/autocomplete endpoint.
/// </summary>
public sealed record GeocodeSuggestion(
    string Text,
    string MagicKey,
    bool IsCollection);

/// <summary>
/// A point used to bias geocode and suggestion results.
/// </summary>
public sealed record GeocodePoint(
    double X,
    double Y,
    int? SpatialReferenceWkid = null);

/// <summary>
/// A rectangular search extent used to constrain geocode and suggestion results.
/// </summary>
public sealed record GeocodeExtent(
    double XMin,
    double YMin,
    double XMax,
    double YMax,
    int? SpatialReferenceWkid = null);

/// <summary>
/// Per-input batch geocode result with partial-failure metadata.
/// </summary>
public sealed record BatchGeocodeResult(
    int InputId,
    string InputAddress,
    string? Status,
    GeocodeResult? Result,
    string? ErrorMessage,
    IReadOnlyDictionary<string, string?> Attributes);

// ── Options records ──────────────────────────────────────────────────────

/// <summary>
/// Options for the forward geocode operation.
/// </summary>
public sealed record ForwardGeocodeOptions
{
    /// <summary>
    /// Maximum number of candidates to return. Defaults to 5.
    /// </summary>
    public int? MaxResults { get; init; }

    /// <summary>
    /// Restrict results to specific country codes (ISO 3166-1 alpha-3).
    /// </summary>
    public IReadOnlyList<string>? CountryCodes { get; init; }

    /// <summary>
    /// The spatial reference WKID for the output geometry. Defaults to 4326 (WGS 84).
    /// </summary>
    public int? SpatialReferenceWkid { get; init; }

    /// <summary>
    /// An opaque key from a prior suggest call to accelerate the lookup.
    /// </summary>
    public string? MagicKey { get; init; }

    /// <summary>
    /// Optional point that biases candidates toward a local search origin.
    /// </summary>
    public GeocodePoint? Location { get; init; }

    /// <summary>
    /// Optional extent that constrains candidates to a local area.
    /// </summary>
    public GeocodeExtent? SearchExtent { get; init; }

    /// <summary>
    /// Optional categories, such as Address, POI, Postal, or custom locator categories.
    /// </summary>
    public IReadOnlyList<string>? Categories { get; init; }

    /// <summary>
    /// Optional provider attribute fields to include in candidate results.
    /// </summary>
    public IReadOnlyList<string>? OutFields { get; init; }
}

/// <summary>
/// Options for the reverse geocode operation.
/// </summary>
public sealed record ReverseGeocodeOptions
{
    /// <summary>
    /// The spatial reference WKID for the output geometry. Defaults to 4326 (WGS 84).
    /// </summary>
    public int? SpatialReferenceWkid { get; init; }
}

/// <summary>
/// Options for the suggest/autocomplete operation.
/// </summary>
public sealed record SuggestOptions
{
    /// <summary>
    /// Maximum number of suggestions to return. Defaults to 5.
    /// </summary>
    public int? MaxResults { get; init; }

    /// <summary>
    /// Restrict suggestions to specific country codes (ISO 3166-1 alpha-3).
    /// </summary>
    public IReadOnlyList<string>? CountryCodes { get; init; }

    /// <summary>
    /// Optional point that biases suggestions toward a local search origin.
    /// </summary>
    public GeocodePoint? Location { get; init; }

    /// <summary>
    /// Optional extent that constrains suggestions to a local area.
    /// </summary>
    public GeocodeExtent? SearchExtent { get; init; }

    /// <summary>
    /// Optional categories, such as Address, POI, Postal, or custom locator categories.
    /// </summary>
    public IReadOnlyList<string>? Categories { get; init; }
}

/// <summary>
/// Options for the batch geocode operation.
/// </summary>
public sealed record BatchGeocodeOptions
{
    /// <summary>
    /// The spatial reference WKID for the output geometry. Defaults to 4326 (WGS 84).
    /// </summary>
    public int? SpatialReferenceWkid { get; init; }

    /// <summary>
    /// Restrict results to specific country codes (ISO 3166-1 alpha-3).
    /// </summary>
    public IReadOnlyList<string>? CountryCodes { get; init; }

    /// <summary>
    /// Optional extent that constrains batch candidates to a local area.
    /// </summary>
    public GeocodeExtent? SearchExtent { get; init; }

    /// <summary>
    /// Optional categories, such as Address, POI, Postal, or custom locator categories.
    /// </summary>
    public IReadOnlyList<string>? Categories { get; init; }

    /// <summary>
    /// Optional provider attribute fields to include in batch results.
    /// </summary>
    public IReadOnlyList<string>? OutFields { get; init; }
}

// ── Raw GeoServices wire models (internal) ───────────────────────────────

/// <summary>
/// Raw GeoServices spatial reference object.
/// </summary>
internal sealed class GeoServicesSpatialReference
{
    [JsonPropertyName("wkid")]
    public int Wkid { get; set; }

    [JsonPropertyName("latestWkid")]
    public int LatestWkid { get; set; }
}

/// <summary>
/// Raw GeoServices point location.
/// </summary>
internal sealed class GeoServicesLocation
{
    [JsonPropertyName("x")]
    public double X { get; set; }

    [JsonPropertyName("y")]
    public double Y { get; set; }

    [JsonPropertyName("spatialReference")]
    public GeoServicesSpatialReference? SpatialReference { get; set; }
}

/// <summary>
/// Raw GeoServices candidate from findAddressCandidates.
/// </summary>
internal sealed class GeoServicesCandidate
{
    [JsonPropertyName("address")]
    public string Address { get; set; } = string.Empty;

    [JsonPropertyName("location")]
    public GeoServicesLocation? Location { get; set; }

    [JsonPropertyName("score")]
    public double Score { get; set; }

    [JsonPropertyName("attributes")]
    public Dictionary<string, object?>? Attributes { get; set; }
}

/// <summary>
/// Raw GeoServices response from findAddressCandidates.
/// </summary>
internal sealed class GeoServicesFindAddressCandidatesResponse
{
    [JsonPropertyName("spatialReference")]
    public GeoServicesSpatialReference? SpatialReference { get; set; }

    [JsonPropertyName("candidates")]
    public List<GeoServicesCandidate>? Candidates { get; set; }
}

internal sealed class GeoServicesRequestSpatialReference
{
    [JsonPropertyName("wkid")]
    public int Wkid { get; set; }
}

internal sealed class GeoServicesRequestPoint
{
    [JsonPropertyName("x")]
    public double X { get; set; }

    [JsonPropertyName("y")]
    public double Y { get; set; }

    [JsonPropertyName("spatialReference")]
    public GeoServicesRequestSpatialReference? SpatialReference { get; set; }
}

internal sealed class GeoServicesRequestExtent
{
    [JsonPropertyName("xmin")]
    public double XMin { get; set; }

    [JsonPropertyName("ymin")]
    public double YMin { get; set; }

    [JsonPropertyName("xmax")]
    public double XMax { get; set; }

    [JsonPropertyName("ymax")]
    public double YMax { get; set; }

    [JsonPropertyName("spatialReference")]
    public GeoServicesRequestSpatialReference? SpatialReference { get; set; }
}

internal sealed class GeoServicesBatchGeocodeRequest
{
    [JsonPropertyName("records")]
    public List<GeoServicesBatchAddressRecord> Records { get; set; } = [];
}

internal sealed class GeoServicesBatchAddressRecord
{
    [JsonPropertyName("attributes")]
    public Dictionary<string, object?> Attributes { get; set; } = new(StringComparer.Ordinal);
}

internal sealed class GeoServicesBatchGeocodeResponse
{
    [JsonPropertyName("locations")]
    public List<GeoServicesBatchLocation>? Locations { get; set; }
}

internal sealed class GeoServicesBatchLocation
{
    [JsonPropertyName("address")]
    public string Address { get; set; } = string.Empty;

    [JsonPropertyName("location")]
    public GeoServicesLocation? Location { get; set; }

    [JsonPropertyName("score")]
    public double Score { get; set; }

    [JsonPropertyName("attributes")]
    public Dictionary<string, object?>? Attributes { get; set; }
}

/// <summary>
/// Raw GeoServices address from reverseGeocode.
/// </summary>
internal sealed class GeoServicesReverseAddress
{
    [JsonPropertyName("Match_addr")]
    public string MatchAddr { get; set; } = string.Empty;
}

/// <summary>
/// Raw GeoServices response from reverseGeocode.
/// </summary>
internal sealed class GeoServicesReverseGeocodeResponse
{
    [JsonPropertyName("address")]
    public GeoServicesReverseAddress? Address { get; set; }

    [JsonPropertyName("location")]
    public GeoServicesLocation? Location { get; set; }
}

/// <summary>
/// Raw GeoServices suggestion from suggest.
/// </summary>
internal sealed class GeoServicesSuggestion
{
    [JsonPropertyName("text")]
    public string Text { get; set; } = string.Empty;

    [JsonPropertyName("magicKey")]
    public string MagicKey { get; set; } = string.Empty;

    [JsonPropertyName("isCollection")]
    public bool IsCollection { get; set; }
}

/// <summary>
/// Raw GeoServices response from suggest.
/// </summary>
internal sealed class GeoServicesSuggestResponse
{
    [JsonPropertyName("suggestions")]
    public List<GeoServicesSuggestion>? Suggestions { get; set; }
}
