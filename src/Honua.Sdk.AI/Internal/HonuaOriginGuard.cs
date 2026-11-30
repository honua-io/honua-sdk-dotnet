// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using Honua.Sdk.AI.Safety;

namespace Honua.Sdk.AI.Internal;

internal static class HonuaOriginGuard
{
    private static readonly string[] BlockedHostSuffixes = [".local", ".localhost", ".internal", ".arpa"];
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

        if (!IPAddress.TryParse(normalized, out var address))
        {
            return false;
        }

        return IsPrivateOrReservedIp(address);
    }

    private static bool IsPrivateOrReservedIp(IPAddress address)
    {
        if (address.IsIPv4MappedToIPv6)
        {
            address = address.MapToIPv4();
        }

        if (IPAddress.IsLoopback(address) ||
            address.Equals(IPAddress.Any) ||
            address.Equals(IPAddress.IPv6Any) ||
            address.Equals(IPAddress.Broadcast) ||
            address.IsIPv6LinkLocal ||
            address.IsIPv6Multicast ||
            address.IsIPv6SiteLocal ||
            address.IsIPv6UniqueLocal)
        {
            return true;
        }

        return address.AddressFamily == AddressFamily.InterNetwork && IsPrivateOrReservedIPv4(address);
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
            192 => b[1] == 168,
            198 => b[1] is 18 or 19,
            _ => false,
        };
    }
}
