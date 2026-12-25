// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Globalization;
using Honua.Sdk.Abstractions;

namespace Honua.Sdk.Admin.Geocoding;

// Record n of the request carries OBJECTID n, counted from one, and the server names that id in ResultID.
// Some servers count from zero, which is certain only when their results are 0 to n - 1 without a gap.
// Any other numbering would put coordinates on the wrong address, so it makes the whole reply invalid.
internal sealed class BatchGeocodeReply(IReadOnlyList<string> addresses, string body)
{
    private const string ResultId = "ResultID";

    private static readonly string[] InputAddressAttributes = ["SingleLine", "IN_SingleLine"];

    public IReadOnlyList<BatchGeocodeResult> Read(IReadOnlyList<GeoServicesBatchLocation> locations)
    {
        var results = new BatchGeocodeResult?[addresses.Count];
        var attributes = locations.Select(location => HonuaGeocodingClient.FlattenAttributes(location.Attributes)).ToArray();
        var ids = attributes.Select(RecordId).ToArray();
        var namesEveryId = attributes.All(result => result.ContainsKey(ResultId));
        var firstId = namesEveryId && ids.Length == addresses.Count && ids.Order().SequenceEqual(Enumerable.Range(0, ids.Length)) ? 0 : 1;
        for (var position = 0; position < locations.Count; position++)
        {
            var result = ResultOf(locations[position], attributes[position], ids[position] - firstId + 1);
            ref var slot = ref results[result.InputId - 1];
            slot = slot is null ? result : throw Invalid($"it answers record {result.InputId} twice");
        }

        return [.. results.Select((result, index) => result ?? Unanswered(index))];
    }

    private BatchGeocodeResult ResultOf(GeoServicesBatchLocation location, Dictionary<string, string?> attributes, int id)
    {
        if (id < 1 || id > addresses.Count)
        {
            throw Invalid($"it answers record {id}, and records 1 to {addresses.Count} were sent");
        }

        var input = addresses[id - 1];
        foreach (var name in InputAddressAttributes)
        {
            if (attributes.TryGetValue(name, out var echoed) && !string.IsNullOrEmpty(echoed)
                && !string.Equals(echoed.Trim(), input.Trim(), StringComparison.OrdinalIgnoreCase))
            {
                throw Invalid($"its answer for record {id} names another address");
            }
        }

        var status = attributes.GetValueOrDefault("Status");
        var match = MatchOf(location, attributes, status);
        return new BatchGeocodeResult(id, input, status, match, match is null ? FailureMessage(status) : null, attributes);
    }

    private int RecordId(Dictionary<string, string?> attributes, int position)
    {
        if (!attributes.TryGetValue(ResultId, out var text))
        {
            return position + 1;
        }

        return int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var id)
            ? id
            : throw Invalid("it has a ResultID that is not a number");
    }

    private static GeocodeResult? MatchOf(GeoServicesBatchLocation location, Dictionary<string, string?> attributes, string? status)
        => location.Location is not { } point || string.Equals(status, "U", StringComparison.OrdinalIgnoreCase)
            ? null
            : new GeocodeResult(location.Address, point.Y, point.X, location.Score, attributes);

    private BatchGeocodeResult Unanswered(int index)
        => new(index + 1, addresses[index], Status: null, Result: null, FailureMessage(null), new Dictionary<string, string?>());

    private static string FailureMessage(string? status)
        => string.IsNullOrWhiteSpace(status)
            ? "No candidate returned for this input address."
            : $"Geocoding service returned status '{status}' for this input address.";

    private HonuaHttpException Invalid(string reason)
        => AdminHttpHelper.Json.Invalid($"The batch geocoding response cannot be matched to the addresses: {reason}.", body);
}
