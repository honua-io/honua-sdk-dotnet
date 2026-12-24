// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text;
using Honua.Sdk.Abstractions.Authentication;
using Honua.Sdk.Abstractions.Features;
using Honua.Sdk.GeoServices.FeatureServer;

namespace Honua.Sdk.GeoServices.Portal.Models;

/// <summary>Resolved GeoServices FeatureServer target parsed from a sharing service URL.</summary>
public sealed record PortalFeatureServiceResolution
{
    /// <summary>Normalized root address including any deployment path prefix.</summary>
    public required Uri BaseAddress { get; init; }

    /// <summary>Services directory path relative to <see cref="BaseAddress"/>, such as <c>rest/services</c>.</summary>
    public required string ServicesPath { get; init; }

    /// <summary>Unescaped service identifier, including folder segments when present.</summary>
    public required string ServiceId { get; init; }

    /// <summary>Canonical FeatureServer root URL without a trailing layer segment.</summary>
    public required Uri ServiceUrl { get; init; }

    /// <summary>Parsed GeoServices service root compatible with <see cref="HonuaFeatureServerClient"/>.</summary>
    public required GeoServicesServiceRoot ServiceRoot { get; init; }

    /// <summary>Layer ID embedded at the end of the source URL, or <see langword="null"/> when targeting the service root.</summary>
    public int? LayerId { get; init; }

    /// <summary>Parses a Feature Service URL (root or layer-suffixed) into a <see cref="PortalFeatureServiceResolution"/>.</summary>
    public static PortalFeatureServiceResolution Parse(Uri serviceUrl, Uri? portalRootAddress = null)
    {
        ArgumentNullException.ThrowIfNull(serviceUrl);
        return TryParse(serviceUrl, portalRootAddress, out var resolution)
            ? resolution
            : throw new ArgumentException(
                $"URL does not target a valid GeoServices FeatureServer endpoint: '{serviceUrl}'.",
                nameof(serviceUrl));
    }

    /// <summary>Parses a Feature Service URL string (root or layer-suffixed) into a <see cref="PortalFeatureServiceResolution"/>.</summary>
    public static PortalFeatureServiceResolution Parse(string serviceUrl, Uri? portalRootAddress = null)
    {
        ArgumentNullException.ThrowIfNull(serviceUrl);
        return TryParseString(serviceUrl, portalRootAddress, out var resolution)
            ? resolution
            : throw new ArgumentException(
                $"URL does not target a valid GeoServices FeatureServer endpoint: '{serviceUrl}'.",
                nameof(serviceUrl));
    }

    /// <summary>Tries to parse a Feature Service URL (root or layer-suffixed) into a <see cref="PortalFeatureServiceResolution"/>.</summary>
    public static bool TryParse(
        Uri? serviceUrl,
        Uri? portalRootAddress,
        [NotNullWhen(true)] out PortalFeatureServiceResolution? resolution)
        => TryParseString(serviceUrl?.OriginalString, portalRootAddress, out resolution);

    /// <summary>Tries to parse a Feature Service URL string (root or layer-suffixed) into a <see cref="PortalFeatureServiceResolution"/>.</summary>
    public static bool TryParse(
        string? serviceUrl,
        Uri? portalRootAddress,
        [NotNullWhen(true)] out PortalFeatureServiceResolution? resolution)
        => TryParseString(serviceUrl, portalRootAddress, out resolution);

    internal static bool TryParseString(
        string? serviceUrl,
        Uri? portalRootAddress,
        [NotNullWhen(true)] out PortalFeatureServiceResolution? resolution)
    {
        resolution = null;
        var candidate = ResolveCandidateUri(serviceUrl, portalRootAddress);
        if (candidate is null)
        {
            return false;
        }

        var segments = candidate.AbsolutePath.Split('/', StringSplitOptions.RemoveEmptyEntries);
        var split = SplitFeatureServerPath(segments);
        if (split is null)
        {
            return false;
        }

        var canonicalPath = "/" + string.Join('/', segments[..split.Value.RootSegmentCount]);
        var serviceRootUri = new Uri(candidate.GetLeftPart(UriPartial.Authority) + canonicalPath, UriKind.Absolute);
        if (!GeoServicesServiceRoot.TryParse(serviceRootUri, out var serviceRoot) ||
            serviceRoot.ServiceType != GeoServicesServiceType.FeatureServer)
        {
            return false;
        }

        resolution = new PortalFeatureServiceResolution
        {
            BaseAddress = serviceRoot.RootAddress,
            ServicesPath = serviceRoot.ServicesPath,
            ServiceId = serviceRoot.ServiceId,
            ServiceUrl = serviceRootUri,
            ServiceRoot = serviceRoot,
            LayerId = split.Value.LayerId,
        };
        return true;
    }

    private static Uri? ResolveCandidateUri(string? serviceUrl, Uri? portalRootAddress)
    {
        if (string.IsNullOrWhiteSpace(serviceUrl) || PortalAddress.ContainsControlCharacter(serviceUrl))
        {
            return null;
        }

        var trimmed = serviceUrl.Trim();
        if (PortalAddress.HasTraversalSegment(trimmed))
        {
            return null;
        }

        Uri? candidate;
        if (trimmed[0] == '/' && !trimmed.StartsWith("//", StringComparison.Ordinal))
        {
            if (portalRootAddress is null || !portalRootAddress.IsAbsoluteUri ||
                !Uri.TryCreate(portalRootAddress, trimmed, out candidate))
            {
                return null;
            }
        }
        else if (!Uri.TryCreate(trimmed, UriKind.Absolute, out candidate))
        {
            return null;
        }

        var isHttp = string.Equals(candidate.Scheme, Uri.UriSchemeHttp, StringComparison.OrdinalIgnoreCase) ||
            string.Equals(candidate.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase);
        return isHttp &&
            !string.IsNullOrEmpty(candidate.Host) &&
            string.IsNullOrEmpty(candidate.UserInfo) &&
            string.IsNullOrEmpty(candidate.Query) &&
            string.IsNullOrEmpty(candidate.Fragment)
            ? candidate
            : null;
    }

    private static FeatureServerPathSplit? SplitFeatureServerPath(string[] segments)
    {
        if (segments.Length < 2)
        {
            return null;
        }

        if (segments.Length >= 3 &&
            segments[^2].Equals(nameof(GeoServicesServiceType.FeatureServer), StringComparison.OrdinalIgnoreCase) &&
            int.TryParse(segments[^1], NumberStyles.None, CultureInfo.InvariantCulture, out var parsedLayerId))
        {
            return new FeatureServerPathSplit(segments.Length - 1, parsedLayerId);
        }

        return segments[^1].Equals(nameof(GeoServicesServiceType.FeatureServer), StringComparison.OrdinalIgnoreCase)
            ? new FeatureServerPathSplit(segments.Length, null)
            : null;
    }

    private readonly record struct FeatureServerPathSplit(int RootSegmentCount, int? LayerId);
}

/// <summary>Options controlling how a resolved Feature Service client is constructed.</summary>
public sealed record PortalFeatureServiceOpenOptions
{
    /// <summary>Optional explicit layer ID override for the returned handle.</summary>
    public int? LayerId { get; init; }

    /// <summary>Optional explicit Portal token overriding the token currently held by the client.</summary>
    public string? Token { get; init; }

    /// <summary>Optional response body size ceiling in bytes for the opened <see cref="HonuaFeatureServerClient"/>.</summary>
    public long? MaxResponseBytes { get; init; }

    /// <summary>Optional primary HTTP message handler factory for the opened FeatureServer transport.</summary>
    public Func<HttpMessageHandler>? PrimaryHttpMessageHandlerFactory { get; init; }

    /// <summary>Describes this record without the values of its secrets.</summary>
    public override string ToString()
    {
        var text = new StringBuilder("PortalFeatureServiceOpenOptions { ");
        (this with { Token = HonuaAuthenticationSupport.RedactSecret(Token) }).PrintMembers(text);
        return text.Append(" }").ToString();
    }
}

/// <summary>Authenticated GeoServices FeatureServer handle opened from a Portal sharing entry.</summary>
public sealed class PortalFeatureServiceHandle : IDisposable
{
    private readonly HttpClient _httpClient;
    private bool _disposed;

    internal PortalFeatureServiceHandle(
        PortalSharingItem item,
        PortalFeatureServiceResolution resolution,
        int? layerId,
        HonuaFeatureServerClient featureServerClient,
        HttpClient httpClient)
    {
        Item = item;
        Resolution = resolution;
        LayerId = layerId;
        FeatureServerClient = featureServerClient;
        _httpClient = httpClient;
    }

    /// <summary>Resolved sharing entry this handle was opened from.</summary>
    public PortalSharingItem Item { get; }

    /// <summary>Parsed FeatureServer URL resolution details.</summary>
    public PortalFeatureServiceResolution Resolution { get; }

    /// <summary>Normalized root address bound to the FeatureServer client.</summary>
    public Uri BaseAddress => Resolution.BaseAddress;

    /// <summary>Canonical FeatureServer root URL.</summary>
    public Uri ServiceUrl => Resolution.ServiceUrl;

    /// <summary>Unescaped service identifier to pass to <see cref="FeatureServerClient"/>.</summary>
    public string ServiceId => Resolution.ServiceId;

    /// <summary>Layer ID from open options or the entry URL, when specified.</summary>
    public int? LayerId { get; }

    /// <summary>Typed GeoServices FeatureServer client wired with the Portal credential.</summary>
    public HonuaFeatureServerClient FeatureServerClient { get; }

    /// <summary>Creates a provider-neutral <see cref="IHonuaSource"/> bound to the handle's resolved <see cref="LayerId"/>.</summary>
    public IHonuaSource AsSource()
        => LayerId is { } layerId
            ? AsSource(layerId)
            : throw new InvalidOperationException(
                $"Portal FeatureService handle '{ServiceId}' does not specify a layer ID. Pass an explicit layer ID to AsSource(int layerId).");

    /// <summary>Creates a provider-neutral <see cref="IHonuaSource"/> bound to the specified layer on this FeatureService.</summary>
    public IHonuaSource AsSource(int layerId)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentOutOfRangeException.ThrowIfNegative(layerId);

        var layerUrl = $"{ServiceUrl.AbsoluteUri.TrimEnd('/')}/{layerId.ToString(CultureInfo.InvariantCulture)}";
        var descriptor = new SourceDescriptor
        {
            Id = $"{ServiceId}/{layerId.ToString(CultureInfo.InvariantCulture)}",
            Protocol = FeatureProtocolIds.GeoServicesFeatureService,
            Locator = new SourceLocator
            {
                Url = layerUrl,
                ServiceId = ServiceId,
                LayerId = layerId,
            },
        };

        return new HonuaSource(
            descriptor,
            FeatureServerClient,
            editClient: FeatureServerClient,
            nativeClient: FeatureServerClient);
    }

    /// <summary>Releases the underlying HTTP client owned by this handle.</summary>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _httpClient.Dispose();
    }
}
