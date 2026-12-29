// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Diagnostics.CodeAnalysis;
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

    /// <summary>Validates a target URI against origin rules and the addresses its host resolves to.</summary>
    public async ValueTask<string> ValidateOriginAsync(
        Uri targetUri,
        string toolName = "",
        CancellationToken cancellationToken = default)
    {
        var origin = ValidateOrigin(targetUri, toolName);
        if (targetUri.HostNameType != UriHostNameType.Dns
            || AllowPrivateNetworks
            || IsAllowedPrivateHost(targetUri.IdnHost, targetUri.Port, targetUri.Scheme))
        {
            return origin;
        }

        var addresses = await TryResolveAsync(targetUri.IdnHost, cancellationToken).ConfigureAwait(false);
        var clientCannotResolveEither = addresses is null && HostAddressResolver is null;
        if (!clientCannotResolveEither)
        {
            RequirePublicAddresses(targetUri.IdnHost, addresses, toolName);
        }

        return origin;
    }

    [SuppressMessage(
        "Reliability",
        "CA2000:Dispose objects before losing scope",
        Justification = "The returned stream owns the socket, and a failed connection disposes it.")]
    private async ValueTask<Stream> ConnectToPublicAddressAsync(
        SocketsHttpConnectionContext context,
        CancellationToken cancellationToken)
    {
        var endPoint = context.DnsEndPoint;
        var socket = new Socket(SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
        try
        {
            var requestScheme = context.InitialRequestMessage?.RequestUri?.Scheme;
            if (IsAllowedPrivateHost(endPoint.Host, endPoint.Port, requestScheme))
            {
                await socket.ConnectAsync(endPoint, cancellationToken).ConfigureAwait(false);
            }
            else
            {
                var resolved = await TryResolveAsync(endPoint.Host, cancellationToken).ConfigureAwait(false);
                var addresses = RequirePublicAddresses(endPoint.Host, resolved, toolName: string.Empty);
                await socket.ConnectAsync([.. addresses], endPoint.Port, cancellationToken).ConfigureAwait(false);
            }

            return new NetworkStream(socket, ownsSocket: true);
        }
        catch
        {
            socket.Dispose();
            throw;
        }
    }

    private bool IsAllowedPrivateHost(string host, int port, string? scheme)
    {
        var normalizedHost = host.TrimEnd('.');
        return HonuaOriginGuard.IsPrivateOrReservedHost(normalizedHost)
            && AllowedOriginUris().Any(allowed => allowed.Port == port
                && string.Equals(allowed.IdnHost.TrimEnd('.'), normalizedHost, StringComparison.OrdinalIgnoreCase)
                && (scheme is null || string.Equals(allowed.Scheme, scheme, StringComparison.OrdinalIgnoreCase)));
    }

    private async ValueTask<IReadOnlyList<IPAddress>?> TryResolveAsync(string host, CancellationToken cancellationToken)
    {
        if (IPAddress.TryParse(host, out var literal))
        {
            return [literal];
        }

        if (HostAddressResolver is null && OperatingSystem.IsBrowser())
        {
            return null;
        }

        try
        {
            return HostAddressResolver is { } resolve
                ? await resolve(host, cancellationToken).ConfigureAwait(false) ?? []
                : await Dns.GetHostAddressesAsync(host, cancellationToken).ConfigureAwait(false);
        }
        catch (SocketException)
        {
            return null;
        }
    }

    private static IReadOnlyList<IPAddress> RequirePublicAddresses(string host, IReadOnlyList<IPAddress>? addresses, string toolName)
    {
        if (addresses is null || addresses.Count == 0)
        {
            throw SsrfViolation(
                toolName,
                $"Host '{host}' did not resolve to any IP addresses.",
                "Verify DNS resolution for the Honua origin.");
        }

        if (addresses.Any(static address => address is null || HonuaOriginGuard.IsPrivateOrReservedIp(address)))
        {
            throw SsrfViolation(
                toolName,
                $"Host '{host}' resolved to a private, loopback, or reserved IP address.",
                "Use an origin that resolves only to public addresses, or set AllowPrivateNetworks = true and list the permitted origins in AllowedOrigins.");
        }

        return addresses;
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
        return AllowedOrigins is null
            ? null
            : new HashSet<string>(AllowedOriginUris().Select(HonuaOriginGuard.NormalizeOrigin), StringComparer.OrdinalIgnoreCase);
    }

    private IEnumerable<Uri> AllowedOriginUris()
        => (AllowedOrigins ?? new HashSet<string>())
            .Select(static raw => Uri.TryCreate(raw.Trim(), UriKind.Absolute, out var uri) ? uri : null)
            .OfType<Uri>();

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
