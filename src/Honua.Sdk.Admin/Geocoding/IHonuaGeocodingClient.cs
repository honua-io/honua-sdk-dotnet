// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

namespace Honua.Sdk.Admin.Geocoding;

/// <summary>
/// Client interface for the Honua Geocoding REST API (GeoServices-compatible).
/// </summary>
public interface IHonuaGeocodingClient
{
    /// <summary>
    /// Geocodes an address string into one or more candidate locations.
    /// </summary>
    Task<IReadOnlyList<GeocodeResult>> ForwardGeocodeAsync(
        string address,
        ForwardGeocodeOptions? options = null,
        CancellationToken cancellationToken = default);

    /// <summary>Reverse geocodes a latitude/longitude pair into a street address, or null when the place has none.</summary>
    Task<ReverseGeocodeResult?> ReverseGeocodeAsync(
        double latitude,
        double longitude,
        ReverseGeocodeOptions? options = null,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Returns autocomplete suggestions for a partial address or place name.
    /// </summary>
    Task<IReadOnlyList<GeocodeSuggestion>> SuggestAsync(
        string text,
        SuggestOptions? options = null,
        CancellationToken cancellationToken = default);

    /// <summary>Geocodes multiple addresses in a single request and returns one entry for each, null where no place matched.</summary>
    Task<IReadOnlyList<GeocodeResult?>> BatchGeocodeAsync(
        IReadOnlyList<string> addresses,
        BatchGeocodeOptions? options = null,
        CancellationToken cancellationToken = default);
}

/// <summary>
/// Extended batch geocoding client that preserves per-input partial-failure details.
/// </summary>
public interface IHonuaBatchGeocodingClient : IHonuaGeocodingClient
{
    /// <summary>
    /// Geocodes multiple addresses and returns one result envelope for each input address.
    /// </summary>
    Task<IReadOnlyList<BatchGeocodeResult>> BatchGeocodeDetailedAsync(
        IReadOnlyList<string> addresses,
        BatchGeocodeOptions? options = null,
        CancellationToken cancellationToken = default);
}
