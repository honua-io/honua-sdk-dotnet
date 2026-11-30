// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Text.Json;
using System.Text.Json.Serialization;

namespace Honua.Sdk.Scenes;

/// <summary>Credential transport mechanism authorized by a scene access-session envelope.</summary>
public enum HonuaSceneCredentialTransportKind
{
    /// <summary>Attaches the short-lived scene access credential as an HTTP request header.</summary>
    Header = 0,

    /// <summary>Attaches the short-lived scene access credential as a URL query parameter at request time.</summary>
    Query = 1,
}

/// <summary>Lifecycle status of an opaque <see cref="HonuaSceneAssetSession"/>.</summary>
public enum HonuaSceneAssetSessionStatus
{
    /// <summary>No access envelope has been acquired yet.</summary>
    Idle = 0,

    /// <summary>An unexpired access envelope is active in host memory.</summary>
    Active = 1,

    /// <summary>An access-envelope acquisition or refresh is currently in flight.</summary>
    Refreshing = 2,

    /// <summary>The last access envelope has expired or been invalidated.</summary>
    Expired = 3,

    /// <summary>The session has been disposed and can no longer authorize requests.</summary>
    Disposed = 4,
}

/// <summary>Server-authoritative origin and canonical path-prefix scope for scene asset credentials.</summary>
public sealed record HonuaSceneAssetScope
{
    /// <summary>Normalized lowercase URI scheme (<c>http</c> or <c>https</c>).</summary>
    public required string Scheme { get; init; }

    /// <summary>Normalized lowercase IDN/DNS host name.</summary>
    public required string Host { get; init; }

    /// <summary>Exact effective TCP port (<c>1..65535</c>).</summary>
    public required int Port { get; init; }

    /// <summary>Canonical path-prefix boundary ending with <c>/</c>.</summary>
    public required string PathPrefix { get; init; }

    /// <summary>Returns whether the target URI canonicalizes cleanly within this exact scope.</summary>
    public bool Matches(Uri targetUri)
    {
        ArgumentNullException.ThrowIfNull(targetUri);

        if (!HonuaSceneUriSecurity.TryCanonicalizeTargetUri(targetUri, out var canonical) || canonical is null)
        {
            return false;
        }

        return MatchesCanonical(canonical);
    }

    internal bool MatchesCanonical(Uri canonicalUri)
        => string.Equals(canonicalUri.Scheme, Scheme, StringComparison.OrdinalIgnoreCase) &&
            string.Equals(HonuaSceneUriSecurity.ToAsciiLower(canonicalUri.IdnHost), Host, StringComparison.Ordinal) &&
            canonicalUri.Port == Port &&
            canonicalUri.AbsolutePath.StartsWith(PathPrefix, StringComparison.Ordinal);
}

/// <summary>Credential-free, serializable diagnostic snapshot of a <see cref="HonuaSceneAssetSession"/>.</summary>
public sealed record HonuaSceneAssetSessionSnapshot
{
    /// <summary>Stable scene identifier bound to the session.</summary>
    public required string SceneId { get; init; }

    /// <summary>Current lifecycle status of the session.</summary>
    public required HonuaSceneAssetSessionStatus Status { get; init; }

    /// <summary>Access-envelope contract version returned by the server, when active.</summary>
    public string? ContractVersion { get; init; }

    /// <summary>Active credential transport kind selected from the server envelope, when active.</summary>
    public HonuaSceneCredentialTransportKind? TransportKind { get; init; }

    /// <summary>HTTP methods authorized by the active access envelope.</summary>
    public IReadOnlyList<string> AllowedMethods { get; init; } = Array.Empty<string>();

    /// <summary>Server-authoritative origin and path scopes bound to the active envelope.</summary>
    public IReadOnlyList<HonuaSceneAssetScope> AssetScopes { get; init; } = Array.Empty<HonuaSceneAssetScope>();

    /// <summary>Hard expiry timestamp of the active access envelope, when available.</summary>
    public DateTimeOffset? ExpiresAt { get; init; }

    /// <summary>Proactive refresh timestamp of the active access envelope, when available.</summary>
    public DateTimeOffset? RefreshAfter { get; init; }

    /// <summary>Total number of successful access-envelope acquisitions performed.</summary>
    public int RefreshCount { get; init; }

    /// <summary>Monotonic generation incremented on every successful acquisition.</summary>
    public int Generation { get; init; }
}

/// <summary>Configuration options for a host-local <see cref="HonuaSceneAssetSession"/>.</summary>
public sealed class HonuaSceneAssetSessionOptions
{
    private const int DefaultMaxRedirects = 5;
    private const int MaxAllowedRedirects = 10;
    private int _maxRedirects = DefaultMaxRedirects;

    /// <summary>Optional preferred credential transport kind; defaults to header when supported.</summary>
    public HonuaSceneCredentialTransportKind? PreferredTransport { get; init; }

    /// <summary>Whether query-parameter transport may be used when header transport is unavailable.</summary>
    public bool AllowQueryTransportFallback { get; init; } = true;

    /// <summary>Maximum manual redirect hops evaluated with credential stripping (<c>0..10</c>).</summary>
    public int MaxRedirects
    {
        get => _maxRedirects;
        init
        {
            if (value is < 0 or > MaxAllowedRedirects)
            {
                throw new ArgumentOutOfRangeException(nameof(value), value, "MaxRedirects must be between 0 and 10.");
            }

            _maxRedirects = value;
        }
    }

    /// <summary>Whether out-of-scope targets and redirects are sent unauthenticated instead of throwing.</summary>
    public bool AllowUnauthenticatedOutOfScopeRequests { get; init; }

    /// <summary>Optional time provider used for expiry and refresh checks.</summary>
    public TimeProvider? TimeProvider { get; init; }

    /// <summary>Optional inner HTTP handler for asset requests; not disposed by the session.</summary>
    public HttpMessageHandler? AssetInnerHandler { get; init; }

    /// <summary>Optional callback invoked with credential-free session snapshots.</summary>
    public Action<HonuaSceneAssetSessionSnapshot>? OnSnapshotChanged { get; init; }
}

internal sealed class HonuaSceneAssetSessionJsonConverter : JsonConverter<HonuaSceneAssetSession>
{
    public override HonuaSceneAssetSession Read(
        ref Utf8JsonReader reader,
        Type typeToConvert,
        JsonSerializerOptions options)
        => throw new NotSupportedException("HonuaSceneAssetSession is an opaque host resource and cannot be deserialized.");

    public override void Write(
        Utf8JsonWriter writer,
        HonuaSceneAssetSession value,
        JsonSerializerOptions options)
        => throw new NotSupportedException("HonuaSceneAssetSession is an opaque host resource and cannot be serialized.");
}

internal sealed record SceneAccessEnvelopeRequest(
    string SceneId,
    HonuaSceneAccessSessionAffordance Affordance,
    Uri EndpointUrl,
    DateTimeOffset UtcNow,
    HonuaSceneAssetSessionOptions Options);

internal sealed record SceneCredentialTransportDescriptor(
    HonuaSceneCredentialTransportKind Kind,
    string Name,
    string ValueTemplate,
    bool Preferred);

internal sealed record SceneAccessEnvelopeState(
    string SceneId,
    string Token,
    string ContractVersion,
    DateTimeOffset ExpiresAt,
    DateTimeOffset RefreshAfter,
    IReadOnlyList<string> AllowedMethods,
    IReadOnlyList<HonuaSceneAssetScope> AssetScopes,
    SceneCredentialTransportDescriptor SelectedTransport,
    IReadOnlyList<string> AllTransportHeaderNames,
    IReadOnlyList<string> AllTransportQueryNames,
    int Generation = 0)
{
    public bool MatchesScope(Uri canonicalUri)
        => AssetScopes.Any(scope => scope.MatchesCanonical(canonicalUri));

    public bool IsMethodAllowed(string method)
        => AllowedMethods.Any(allowed => string.Equals(allowed, method, StringComparison.OrdinalIgnoreCase));

    public override string ToString()
        => $"SceneAccessEnvelopeState {{ SceneId = {SceneId}, Token = [redacted], ExpiresAt = {ExpiresAt:O}, ContractVersion = {ContractVersion} }}";
}
