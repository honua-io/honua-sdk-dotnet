// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Net.Http.Headers;
using System.Text.Json;
using Honua.Sdk.Abstractions.Http;

namespace Honua.Sdk.Catalogs.Stac;

// A page is read with GET, or with POST when it has a body. Two requests are equal when they read the same page.
internal sealed class StacPageRequest(Uri address, JsonElement? body = null, IReadOnlyDictionary<string, string>? linkHeaders = null)
    : IEquatable<StacPageRequest>
{
    private static readonly HashSet<string> RestrictedHeaders = new(StringComparer.OrdinalIgnoreCase)
    {
        "Authorization",
        "X-API-Key",
        "Cookie",
        "Host",
        "Proxy-Authorization",
    };

    private readonly string? _json = body is { } json ? JsonSerializer.Serialize(json, StacJsonContext.Default.JsonElement) : null;

    private readonly KeyValuePair<string, string>[] _sentHeaders = linkHeaders is null
        ? []
        : [.. linkHeaders
            .Where(static header => !string.IsNullOrWhiteSpace(header.Key) && !RestrictedHeaders.Contains(header.Key.Trim()))
            .OrderBy(static header => header.Key, StringComparer.Ordinal)];

    public Uri Address { get; } = address;

    public StacPageRequest At(Uri servedBy) => new(servedBy, body, linkHeaders);

    public HttpRequestMessage CreateMessage()
    {
        HttpRequestMessage request;
        if (_json is null)
        {
            request = new HttpRequestMessage(HttpMethod.Get, Address);
        }
        else
        {
            request = new HttpRequestMessage(HttpMethod.Post, Address)
            {
                Content = new StringContent(_json, new MediaTypeHeaderValue("application/json")),
            };
            request.MarkRead();
        }

        foreach (var (name, value) in _sentHeaders)
        {
            request.Headers.TryAddWithoutValidation(name, value);
        }

        return request;
    }

    public bool Equals(StacPageRequest? other)
        => other is not null && Address == other.Address && _json == other._json && _sentHeaders.SequenceEqual(other._sentHeaders);

    public override bool Equals(object? obj) => Equals(obj as StacPageRequest);

    public override int GetHashCode() => HashCode.Combine(Address, _json, _sentHeaders.Length);
}
