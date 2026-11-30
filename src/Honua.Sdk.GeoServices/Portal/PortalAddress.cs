// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Diagnostics.CodeAnalysis;
using Honua.Sdk.Abstractions;

namespace Honua.Sdk.GeoServices.Portal;

/// <summary>Normalized Honua root and <c>/sharing/rest</c> addresses for the Portal facade client.</summary>
public sealed record PortalAddress
{
    private const string SharingSegment = "sharing";
    private const string RestSegment = "rest";

    /// <summary>Normalized absolute Honua server root address including any deployment path prefix, ending with <c>/</c>.</summary>
    public required Uri RootAddress { get; init; }

    /// <summary>Normalized absolute <c>/sharing/rest/</c> endpoint base address, ending with <c>/</c>.</summary>
    public required Uri SharingRestAddress { get; init; }

    /// <summary>Parses a Honua root URL or <c>/sharing/rest</c> URL into a normalized <see cref="PortalAddress"/>.</summary>
    public static PortalAddress Parse(Uri portalUrl)
    {
        ArgumentNullException.ThrowIfNull(portalUrl);
        return TryParse(portalUrl, out var address)
            ? address
            : throw new ArgumentException(
                "Portal URL must be an absolute HTTP or HTTPS URL targeting a Honua root or /sharing/rest endpoint without credentials, query, fragment, or traversal segments.",
                nameof(portalUrl));
    }

    /// <summary>Parses a Honua root URL or <c>/sharing/rest</c> URL string into a normalized <see cref="PortalAddress"/>.</summary>
    public static PortalAddress Parse(string portalUrl)
    {
        ArgumentNullException.ThrowIfNull(portalUrl);
        return TryParseString(portalUrl, out var address)
            ? address
            : throw new ArgumentException(
                "Portal URL must be an absolute HTTP or HTTPS URL targeting a Honua root or /sharing/rest endpoint without credentials, query, fragment, or traversal segments.",
                nameof(portalUrl));
    }

    /// <summary>Tries to parse a Honua root URL or <c>/sharing/rest</c> URL into a normalized <see cref="PortalAddress"/>.</summary>
    public static bool TryParse(string? portalUrl, [NotNullWhen(true)] out PortalAddress? address)
        => TryParseString(portalUrl, out address);

    private static bool TryParseString(string? portalUrl, [NotNullWhen(true)] out PortalAddress? address)
    {
        address = null;
        if (string.IsNullOrWhiteSpace(portalUrl) || ContainsControlCharacter(portalUrl))
        {
            return false;
        }

        var trimmed = portalUrl.Trim();
        if (!Uri.TryCreate(trimmed, UriKind.Absolute, out var uri))
        {
            return false;
        }

        return TryParseCore(uri, trimmed, out address);
    }

    /// <summary>Tries to parse a Honua root URL or <c>/sharing/rest</c> URL into a normalized <see cref="PortalAddress"/>.</summary>
    public static bool TryParse(Uri? portalUrl, [NotNullWhen(true)] out PortalAddress? address)
    {
        address = null;
        if (portalUrl is null || !portalUrl.IsAbsoluteUri)
        {
            return false;
        }

        return TryParseCore(portalUrl, portalUrl.OriginalString, out address);
    }

    internal static PortalAddress ParseForOptions(Uri? baseAddress)
    {
        HonuaClientOptionsValidation.ValidateBaseAddress(baseAddress, "Honua Portal");
        return TryParse(baseAddress, out var address)
            ? address
            : throw new HonuaConfigurationException(
                "Honua Portal BaseAddress must be an absolute HTTP or HTTPS URL targeting a Honua root or /sharing/rest endpoint without credentials, query, fragment, or traversal segments.");
    }

    private static bool TryParseCore(Uri uri, string rawText, [NotNullWhen(true)] out PortalAddress? address)
    {
        address = null;
        if (ContainsControlCharacter(rawText))
        {
            return false;
        }

        if (!string.Equals(uri.Scheme, Uri.UriSchemeHttp, StringComparison.OrdinalIgnoreCase) &&
            !string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        if (string.IsNullOrEmpty(uri.Host) ||
            !string.IsNullOrEmpty(uri.UserInfo) ||
            !string.IsNullOrEmpty(uri.Query) ||
            !string.IsNullOrEmpty(uri.Fragment) ||
            HasTraversalSegment(rawText))
        {
            return false;
        }

        var segments = uri.AbsolutePath.Split('/', StringSplitOptions.RemoveEmptyEntries);
        var rootSegmentCount = segments.Length;
        if (segments.Length >= 2 &&
            segments[^2].Equals(SharingSegment, StringComparison.OrdinalIgnoreCase) &&
            segments[^1].Equals(RestSegment, StringComparison.OrdinalIgnoreCase))
        {
            rootSegmentCount -= 2;
        }

        var authority = uri.GetLeftPart(UriPartial.Authority);
        var rootPrefix = rootSegmentCount == 0
            ? "/"
            : "/" + string.Join('/', segments[..rootSegmentCount]) + "/";

        address = new PortalAddress
        {
            RootAddress = new Uri(authority + rootPrefix, UriKind.Absolute),
            SharingRestAddress = new Uri(authority + rootPrefix + "sharing/rest/", UriKind.Absolute),
        };
        return true;
    }

    internal static bool ContainsControlCharacter(string value)
    {
        foreach (var ch in value)
        {
            if (char.IsControl(ch))
            {
                return true;
            }
        }

        return false;
    }

    internal static bool HasTraversalSegment(string rawUrl)
    {
        var schemeEnd = rawUrl.IndexOf("://", StringComparison.Ordinal);
        var pathStart = schemeEnd >= 0
            ? rawUrl.IndexOf('/', schemeEnd + 3, StringComparison.Ordinal)
            : 0;
        if (pathStart < 0)
        {
            return false;
        }

        var path = rawUrl[pathStart..];
        var stopIndex = path.IndexOfAny(['?', '#']);
        if (stopIndex >= 0)
        {
            path = path[..stopIndex];
        }

        foreach (var segment in path.Split('/', StringSplitOptions.RemoveEmptyEntries))
        {
            var decoded = Uri.UnescapeDataString(segment);
            if (decoded is "." or ".." ||
                decoded.Contains('/', StringComparison.Ordinal) ||
                decoded.Contains('\\', StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }
}
