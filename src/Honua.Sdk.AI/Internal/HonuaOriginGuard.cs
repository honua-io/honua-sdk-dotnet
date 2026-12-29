// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Net;
using System.Net.Sockets;

namespace Honua.Sdk.AI.Internal;

internal static class HonuaOriginGuard
{
    private static readonly string[] BlockedHostSuffixes =
    [
        ".local",
        ".localhost",
        ".internal",
        ".arpa",
        ".localdomain",
        ".svc",
    ];

    private static readonly HashSet<string> BlockedHostnames = new(StringComparer.OrdinalIgnoreCase)
    {
        "localhost",
        "metadata.google.internal",
        "metadata",
        "instance-data",
    };

    [SuppressMessage(
        "Globalization",
        "CA1308:Normalize strings to uppercase",
        Justification = "RFC 3986 origins require lowercase scheme and host normalization.")]
    internal static string NormalizeOrigin(Uri uri)
    {
        ArgumentNullException.ThrowIfNull(uri);
        if (!uri.IsAbsoluteUri || string.IsNullOrWhiteSpace(uri.Host))
        {
            throw new ArgumentException("Target URI must be an absolute URI with a host.", nameof(uri));
        }

        var scheme = uri.Scheme.ToLowerInvariant();
        var host = uri.IdnHost.TrimEnd('.').ToLowerInvariant();
        var formattedHost = host.Contains(':', StringComparison.Ordinal) ? $"[{host}]" : host;
        return uri.IsDefaultPort
            ? $"{scheme}://{formattedHost}"
            : string.Create(CultureInfo.InvariantCulture, $"{scheme}://{formattedHost}:{uri.Port}");
    }

    internal static bool HasAuthorityUserInfo(Uri uri)
    {
        if (!string.IsNullOrEmpty(uri.UserInfo))
        {
            return true;
        }

        var raw = uri.OriginalString;
        var schemeSep = raw.IndexOf("://", StringComparison.Ordinal);
        if (schemeSep < 0)
        {
            return false;
        }

        var authorityStart = schemeSep + 3;
        var authorityEnd = raw.IndexOfAny(['/', '?', '#'], authorityStart);
        var authority = authorityEnd < 0 ? raw.AsSpan(authorityStart) : raw.AsSpan(authorityStart, authorityEnd - authorityStart);
        return authority.Contains('@');
    }

    internal static bool IsPrivateOrReservedHost(string host)
    {
        var normalized = host.Trim().Trim('[', ']').TrimEnd('.');
        if (string.IsNullOrWhiteSpace(normalized) || BlockedHostnames.Contains(normalized))
        {
            return true;
        }

        if (BlockedHostSuffixes.Any(suffix => normalized.EndsWith(suffix, StringComparison.OrdinalIgnoreCase)))
        {
            return true;
        }

        return IPAddress.TryParse(normalized, out var address) && IsPrivateOrReservedIp(address);
    }

    internal static bool IsPrivateOrReservedIp(IPAddress address)
    {
        if (address.IsIPv4MappedToIPv6
            || (address.AddressFamily == AddressFamily.InterNetworkV6 && address.ScopeId != 0)
            || IPAddress.IsLoopback(address)
            || address.Equals(IPAddress.Any)
            || address.Equals(IPAddress.IPv6Any)
            || address.Equals(IPAddress.Broadcast)
            || address.IsIPv6LinkLocal
            || address.IsIPv6Multicast
            || address.IsIPv6SiteLocal
            || address.IsIPv6UniqueLocal)
        {
            return true;
        }

        return address.AddressFamily switch
        {
            AddressFamily.InterNetwork => IsPrivateOrReservedIPv4(address),
            AddressFamily.InterNetworkV6 => IsPrivateOrReservedIPv6(address),
            _ => true,
        };
    }

    private static bool IsPrivateOrReservedIPv4(IPAddress address)
    {
        Span<byte> b = stackalloc byte[4];
        if (!address.TryWriteBytes(b, out _))
        {
            return true;
        }

        return b[0] switch
        {
            0 or 10 or 127 or >= 224 => true,
            100 => b[1] is >= 64 and <= 127,
            169 => b[1] == 254,
            172 => b[1] is >= 16 and <= 31,
            192 => b[1] == 168 || (b[1] == 0 && b[2] is 0 or 2) || (b[1] == 88 && b[2] == 99),
            198 => b[1] is 18 or 19 || (b[1] == 51 && b[2] == 100),
            203 => b[1] == 0 && b[2] == 113,
            _ => false,
        };
    }

    private static bool IsPrivateOrReservedIPv6(IPAddress address)
    {
        Span<byte> b = stackalloc byte[16];
        if (!address.TryWriteBytes(b, out _))
        {
            return true;
        }

        return IsIpv4EmbeddedIPv6(b)
            || IsNat64IPv6(b)
            || IsDiscardDummyOrUniqueLocalIPv6(b)
            || IsReserved2001Or6To4IPv6(b)
            || IsDocumentationOrSegmentRoutingIPv6(b);
    }

    private static bool IsIpv4EmbeddedIPv6(ReadOnlySpan<byte> b)
    {
        if (IsAllZero(b[..12]))
        {
            return true;
        }

        if (IsAllZero(b[..10]) && b[10] == 0xff && b[11] == 0xff)
        {
            return true;
        }

        return IsAllZero(b[..8]) && b[8] == 0xff && b[9] == 0xff && b[10] == 0x00 && b[11] == 0x00;
    }

    private static bool IsNat64IPv6(ReadOnlySpan<byte> b)
    {
        if (b[0] != 0x00 || b[1] != 0x64 || b[2] != 0xff || b[3] != 0x9b)
        {
            return false;
        }

        return IsAllZero(b[4..12]) || (b[4] == 0x00 && b[5] == 0x01);
    }

    private static bool IsDiscardDummyOrUniqueLocalIPv6(ReadOnlySpan<byte> b)
    {
        if ((b[0] & 0xfe) == 0xfc)
        {
            return true;
        }

        return b[0] == 0x01 && b[1] == 0x00 && IsAllZero(b[2..7]) && b[7] <= 0x01;
    }

    private static bool IsReserved2001Or6To4IPv6(ReadOnlySpan<byte> b)
    {
        if (b[0] == 0x20 && b[1] == 0x02)
        {
            return true;
        }

        if (b[0] != 0x20 || b[1] != 0x01)
        {
            return false;
        }

        return (b[2] & 0xfe) == 0x00 || (b[2] == 0x0d && b[3] == 0xb8);
    }

    private static bool IsDocumentationOrSegmentRoutingIPv6(ReadOnlySpan<byte> b)
        => (b[0] == 0x3f && b[1] == 0xff && (b[2] & 0xf0) == 0x00)
            || (b[0] == 0x5f && b[1] == 0x00);

    private static bool IsAllZero(ReadOnlySpan<byte> bytes)
        => bytes.IndexOfAnyExcept((byte)0) < 0;
}
