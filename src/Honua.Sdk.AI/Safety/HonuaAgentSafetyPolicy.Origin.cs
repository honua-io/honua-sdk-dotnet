// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Net;
using System.Net.Sockets;
using Honua.Sdk.AI.Internal;

namespace Honua.Sdk.AI.Safety;

public sealed partial class HonuaAgentSafetyPolicy
{
    /// <summary>Validates a target URI against scheme, embedded-credential, SSRF, and origin-allowlist rules.</summary>
    public string ValidateOrigin(Uri targetUri, string toolName = "")
    {
        ArgumentNullException.ThrowIfNull(targetUri);
        CheckUriStructure(targetUri, toolName);

        var origin = HonuaOriginGuard.NormalizeOrigin(targetUri);
        var normalizedAllowed = NormalizeAllowedOrigins();
        var explicitlyAllowed = normalizedAllowed is not null && normalizedAllowed.Contains(origin);
        if (normalizedAllowed is not null && !explicitlyAllowed)
        {
            throw new HonuaAgentSafetyViolation(new HonuaSafetyViolationInfo
            {
                ViolationCode = HonuaSafetyViolationCode.OriginNotAllowed,
                ToolName = toolName,
                Message = $"Origin '{origin}' is not in HonuaAgentSafetyPolicy.AllowedOrigins.",
                Guidance = "Use an approved Honua origin or add this origin explicitly to AllowedOrigins.",
            });
        }

        CheckSchemeAndNetwork(new OriginValidationContext { Uri = targetUri, ToolName = toolName, ExplicitlyAllowed = explicitlyAllowed });
        return origin;
    }

    /// <summary>Validates a target URI against origin, SSRF, and optional DNS-resolved IP address rules.</summary>
    public async ValueTask<string> ValidateOriginAsync(
        Uri targetUri,
        string toolName = "",
        CancellationToken cancellationToken = default)
    {
        var origin = ValidateOrigin(targetUri, toolName);
        if (AllowPrivateNetworks || HostAddressResolver is null || targetUri.HostNameType != UriHostNameType.Dns)
        {
            return origin;
        }

        await ValidateResolvedAddressesAsync(targetUri.IdnHost, toolName, cancellationToken).ConfigureAwait(false);
        return origin;
    }

    private async ValueTask ValidateResolvedAddressesAsync(
        string host,
        string toolName,
        CancellationToken cancellationToken)
    {
        IReadOnlyList<IPAddress> addresses;
        try
        {
            addresses = await HostAddressResolver!(host, cancellationToken).ConfigureAwait(false);
        }
        catch (SocketException)
        {
            throw SsrfViolation(
                toolName,
                $"DNS resolution failed for host '{host}'.",
                "Verify DNS resolution for the Honua origin and configure HttpClients with AllowAutoRedirect = false.");
        }

        if (addresses is null || addresses.Count == 0)
        {
            throw SsrfViolation(
                toolName,
                $"Host '{host}' did not resolve to any IP addresses.",
                "Verify DNS resolution for the Honua origin and configure HttpClients with AllowAutoRedirect = false.");
        }

        foreach (var address in addresses)
        {
            if (address is null || HonuaOriginGuard.IsPrivateOrReservedIp(address))
            {
                throw SsrfViolation(
                    toolName,
                    $"Host '{host}' resolved to a private, loopback, or reserved IP address.",
                    "Ensure the Honua server resolves only to public IP addresses and configure HttpClients with AllowAutoRedirect = false.");
            }
        }
    }

    private static HonuaAgentSafetyViolation SsrfViolation(string toolName, string message, string guidance)
        => new(new HonuaSafetyViolationInfo
        {
            ViolationCode = HonuaSafetyViolationCode.SsrfBlocked,
            ToolName = toolName,
            Message = message,
            Guidance = guidance,
        });

    private static void CheckUriStructure(Uri targetUri, string toolName)
    {
        if (!targetUri.IsAbsoluteUri || string.IsNullOrWhiteSpace(targetUri.Host))
        {
            throw new HonuaAgentSafetyViolation(new HonuaSafetyViolationInfo
            {
                ViolationCode = HonuaSafetyViolationCode.OriginNotAllowed,
                ToolName = toolName,
                Message = "Target URL must be an absolute URI with a host.",
                Guidance = "Configure the Honua client with a valid https:// base URL and AllowAutoRedirect = false.",
            });
        }

        if (HonuaOriginGuard.HasAuthorityUserInfo(targetUri))
        {
            throw new HonuaAgentSafetyViolation(new HonuaSafetyViolationInfo
            {
                ViolationCode = HonuaSafetyViolationCode.SsrfBlocked,
                ToolName = toolName,
                Message = "Target URL must not embed userinfo credentials.",
                Guidance = "Remove embedded credentials from the base URL and use SDK authentication options.",
            });
        }
    }

    private HashSet<string>? NormalizeAllowedOrigins()
    {
        if (AllowedOrigins is null)
        {
            return null;
        }

        var normalized = AllowedOrigins
            .Select(static raw => Uri.TryCreate(raw.Trim(), UriKind.Absolute, out var uri) ? HonuaOriginGuard.NormalizeOrigin(uri) : null)
            .Where(static origin => origin is not null)
            .Select(static origin => origin!);
        return new HashSet<string>(normalized, StringComparer.OrdinalIgnoreCase);
    }

    private void CheckSchemeAndNetwork(OriginValidationContext ctx)
    {
        var isHttps = string.Equals(ctx.Uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase);
        var isHttp = string.Equals(ctx.Uri.Scheme, Uri.UriSchemeHttp, StringComparison.OrdinalIgnoreCase);
        var httpBlocked = !isHttps && !AllowPrivateNetworks && !ctx.ExplicitlyAllowed;
        if ((!isHttps && !isHttp) || httpBlocked)
        {
            throw new HonuaAgentSafetyViolation(new HonuaSafetyViolationInfo
            {
                ViolationCode = HonuaSafetyViolationCode.SsrfBlocked,
                ToolName = ctx.ToolName,
                Message = $"Scheme '{ctx.Uri.Scheme}' is blocked by HonuaAgentSafetyPolicy.",
                Guidance = "Use an https:// Honua server URL with AllowAutoRedirect = false, or explicitly allow the origin in AllowedOrigins.",
            });
        }

        if (!AllowPrivateNetworks && !ctx.ExplicitlyAllowed && HonuaOriginGuard.IsPrivateOrReservedHost(ctx.Uri.Host))
        {
            throw new HonuaAgentSafetyViolation(new HonuaSafetyViolationInfo
            {
                ViolationCode = HonuaSafetyViolationCode.SsrfBlocked,
                ToolName = ctx.ToolName,
                Message = $"Host '{ctx.Uri.Host}' targets a private, loopback, or reserved network address.",
                Guidance = "Use a public Honua origin with AllowAutoRedirect = false, or set AllowPrivateNetworks = true for local development.",
            });
        }
    }

    private readonly record struct OriginValidationContext
    {
        public required Uri Uri { get; init; }
        public required string ToolName { get; init; }
        public bool ExplicitlyAllowed { get; init; }
    }
}
