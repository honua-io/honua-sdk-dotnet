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

    public Uri Address { get; } = address;

    public StacPageRequest At(Uri servedBy) => new(servedBy, body, linkHeaders);

    public HttpRequestMessage CreateMessage()
    {
        if (_json is null)
        {
            return new HttpRequestMessage(HttpMethod.Get, Address);
        }

        var request = new HttpRequestMessage(HttpMethod.Post, Address)
        {
            Content = new StringContent(_json, new MediaTypeHeaderValue("application/json")),
        };
        request.MarkRead();
        var allowedHeaders = linkHeaders?.Where(
            static header => !string.IsNullOrWhiteSpace(header.Key) && !RestrictedHeaders.Contains(header.Key.Trim()));
        foreach (var (name, value) in allowedHeaders ?? [])
        {
            request.Headers.TryAddWithoutValidation(name, value);
        }

        return request;
    }

    public bool Equals(StacPageRequest? other) => other is not null && Address == other.Address && _json == other._json;

    public override bool Equals(object? obj) => Equals(obj as StacPageRequest);

    public override int GetHashCode() => HashCode.Combine(Address, _json);
}
