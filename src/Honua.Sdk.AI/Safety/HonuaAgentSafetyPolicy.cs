// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Honua.Sdk.AI.Internal;
using Honua.Sdk.AI.Models;

namespace Honua.Sdk.AI.Safety;

/// <summary>Guardrails applied before and after every Honua AI agent tool invocation; read-only by default.</summary>
public sealed class HonuaAgentSafetyPolicy
{
    /// <summary>Default maximum feature or search rows returned per tool call (1,000).</summary>
    public const int DefaultMaxFeatures = 1000;

    /// <summary>Default maximum UTF-8 serialized response size in bytes (1 MiB).</summary>
    public const int DefaultMaxResponseBytes = 1_048_576;

    private static readonly string[] LimitKeys = ["limit", "result_record_count", "num", "max_features"];
    private int _maxFeatures = DefaultMaxFeatures;
    private int _maxResponseBytes = DefaultMaxResponseBytes;

    /// <summary>Allows mutating or job-executing tools when true; defaults to false (strict read-only).</summary>
    public bool AllowMutations { get; init; }

    /// <summary>Optional allowlist of canonical tool names permitted for advertisement and invocation.</summary>
    public IReadOnlySet<string>? AllowedTools { get; init; }

    /// <summary>Denylist of canonical tool names unconditionally rejected by this policy.</summary>
    public IReadOnlySet<string> DeniedTools { get; init; } = new HashSet<string>(StringComparer.Ordinal);

    /// <summary>Maximum features or items permitted per query tool call (default: 1,000).</summary>
    public int MaxFeatures
    {
        get => _maxFeatures;
        init
        {
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(value);
            _maxFeatures = value;
        }
    }

    /// <summary>Maximum serialized JSON payload size in UTF-8 bytes per tool response (default: 1 MiB).</summary>
    public int MaxResponseBytes
    {
        get => _maxResponseBytes;
        init
        {
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(value);
            _maxResponseBytes = value;
        }
    }

    /// <summary>Requires a confirmation delegate or token before running mutating tools (default: true).</summary>
    public bool RequireConfirmationForMutations { get; init; } = true;

    /// <summary>Optional host-issued confirmation token verified in constant time for mutating calls.</summary>
    public string? ConfirmationToken { get; init; }

    /// <summary>Optional asynchronous confirmation delegate invoked before mutating calls execute.</summary>
    public HonuaConfirmationHandler? ConfirmationHandler { get; init; }

    /// <summary>Optional allowlist of normalized origins (scheme + host + non-default port) permitted for tool calls.</summary>
    public IReadOnlySet<string>? AllowedOrigins { get; init; }

    /// <summary>Permits private, loopback, or HTTP origins for local development when true; defaults to false.</summary>
    public bool AllowPrivateNetworks { get; init; }

    /// <summary>Returns whether a tool specification is eligible to be advertised under this policy.</summary>
    public bool IsToolPermitted(HonuaToolSpec spec)
    {
        ArgumentNullException.ThrowIfNull(spec);
        if (DeniedTools.Contains(spec.Name))
        {
            return false;
        }

        if (AllowedTools is not null && !AllowedTools.Contains(spec.Name))
        {
            return false;
        }

        return !IsMutating(spec) || AllowMutations;
    }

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

    private static void CheckUriStructure(Uri targetUri, string toolName)
    {
        if (!targetUri.IsAbsoluteUri || string.IsNullOrWhiteSpace(targetUri.Host))
        {
            throw new HonuaAgentSafetyViolation(new HonuaSafetyViolationInfo
            {
                ViolationCode = HonuaSafetyViolationCode.OriginNotAllowed,
                ToolName = toolName,
                Message = "Target URL must be an absolute URI with a host.",
                Guidance = "Configure the Honua client with a valid https:// base URL.",
            });
        }

        if (!string.IsNullOrEmpty(targetUri.UserInfo))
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

    /// <summary>Authorizes a tool invocation and returns sanitized, limit-clamped arguments.</summary>
    public async ValueTask<IReadOnlyDictionary<string, JsonElement>> AuthorizeAsync(
        HonuaToolSpec spec,
        IReadOnlyDictionary<string, JsonElement> arguments,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(spec);
        ArgumentNullException.ThrowIfNull(arguments);

        CheckToolLists(spec);
        string? providedToken = null;
        var cleaned = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
        foreach (var (key, value) in arguments)
        {
            if (string.Equals(key, "confirmation_token", StringComparison.Ordinal))
            {
                if (value.ValueKind == JsonValueKind.String)
                {
                    providedToken = value.GetString();
                }

                continue;
            }

            cleaned[key] = value;
        }

        if (IsMutating(spec))
        {
            var confirmationRequest = new HonuaConfirmationRequest
            {
                ToolName = spec.Name,
                Effect = spec.Effect,
                Arguments = HonuaJsonSanitizer.SanitizeArguments(cleaned),
                ConfirmationToken = providedToken,
            };
            await CheckMutationAuthorizationAsync(confirmationRequest, cancellationToken).ConfigureAwait(false);
        }

        return ClampLimits(spec.Name, cleaned);
    }

    /// <summary>Verifies that a serialized JSON payload fits within <see cref="MaxResponseBytes"/> and returns its byte count.</summary>
    public int EnforceResponseBudget(string toolName, JsonElement payload)
    {
        var bytes = HonuaJsonSanitizer.MeasureJsonBytes(payload);
        if (bytes > MaxResponseBytes)
        {
            throw new HonuaAgentSafetyViolation(new HonuaSafetyViolationInfo
            {
                ViolationCode = HonuaSafetyViolationCode.ResponseTooLarge,
                ToolName = toolName,
                Message = $"Tool '{toolName}' response ({bytes} bytes) exceeds policy limit ({MaxResponseBytes} bytes).",
                Guidance = "Narrow the query using a selective where clause, fewer out_fields, or a smaller limit.",
                Details = new Dictionary<string, string>(StringComparer.Ordinal)
                {
                    ["response_bytes"] = bytes.ToString(CultureInfo.InvariantCulture),
                    ["max_response_bytes"] = MaxResponseBytes.ToString(CultureInfo.InvariantCulture),
                },
            });
        }

        return bytes;
    }

    /// <summary>Recursively strips sensitive credential keys from a JSON element without reflection.</summary>
    public static JsonElement SanitizeJsonElement(JsonElement value) => HonuaJsonSanitizer.SanitizeElement(value);

    private readonly record struct OriginValidationContext
    {
        public required Uri Uri { get; init; }
        public required string ToolName { get; init; }
        public bool ExplicitlyAllowed { get; init; }
    }

    private static bool IsMutating(HonuaToolSpec spec)
        => spec.IsMutating || spec.Effect != HonuaToolEffect.Read;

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
                Guidance = "Use an https:// Honua server URL or explicitly allow the origin in AllowedOrigins.",
            });
        }

        if (!AllowPrivateNetworks && !ctx.ExplicitlyAllowed && HonuaOriginGuard.IsPrivateOrReservedHost(ctx.Uri.Host))
        {
            throw new HonuaAgentSafetyViolation(new HonuaSafetyViolationInfo
            {
                ViolationCode = HonuaSafetyViolationCode.SsrfBlocked,
                ToolName = ctx.ToolName,
                Message = $"Host '{ctx.Uri.Host}' targets a private, loopback, or reserved network address.",
                Guidance = "Use a public Honua origin or set AllowPrivateNetworks = true for local development.",
            });
        }
    }

    private void CheckToolLists(HonuaToolSpec spec)
    {
        if (DeniedTools.Contains(spec.Name))
        {
            throw new HonuaAgentSafetyViolation(new HonuaSafetyViolationInfo
            {
                ViolationCode = HonuaSafetyViolationCode.ToolDenied,
                ToolName = spec.Name,
                Message = $"Tool '{spec.Name}' is explicitly denied by policy.",
                Guidance = "Choose an allowed read-only tool or update HonuaAgentSafetyPolicy.DeniedTools.",
            });
        }

        if (AllowedTools is not null && !AllowedTools.Contains(spec.Name))
        {
            throw new HonuaAgentSafetyViolation(new HonuaSafetyViolationInfo
            {
                ViolationCode = HonuaSafetyViolationCode.ToolNotAllowed,
                ToolName = spec.Name,
                Message = $"Tool '{spec.Name}' is not in HonuaAgentSafetyPolicy.AllowedTools.",
                Guidance = "Inspect permitted tools with ListTools() or add this tool to AllowedTools.",
            });
        }
    }

    private async ValueTask CheckMutationAuthorizationAsync(
        HonuaConfirmationRequest request,
        CancellationToken cancellationToken)
    {
        if (!AllowMutations)
        {
            throw new HonuaAgentSafetyViolation(new HonuaSafetyViolationInfo
            {
                ViolationCode = HonuaSafetyViolationCode.MutationDisabled,
                ToolName = request.ToolName,
                Message = $"Tool '{request.ToolName}' is mutating while AllowMutations is false.",
                Guidance = "Enable AllowMutations = true with a confirmation handler or token on HonuaAgentSafetyPolicy.",
            });
        }

        if (RequireConfirmationForMutations)
        {
            await VerifyConfirmationAsync(request, cancellationToken).ConfigureAwait(false);
        }
    }

    private async ValueTask VerifyConfirmationAsync(
        HonuaConfirmationRequest request,
        CancellationToken cancellationToken)
    {
        if (ConfirmationHandler is not null)
        {
            if (!await ConfirmationHandler(request, cancellationToken).ConfigureAwait(false))
            {
                throw new HonuaAgentSafetyViolation(new HonuaSafetyViolationInfo
                {
                    ViolationCode = HonuaSafetyViolationCode.ConfirmationRejected,
                    ToolName = request.ToolName,
                    Message = $"Confirmation handler rejected mutating tool '{request.ToolName}'.",
                    Guidance = "Obtain explicit user approval before retrying this mutating tool.",
                });
            }

            return;
        }

        if (!string.IsNullOrEmpty(ConfirmationToken))
        {
            VerifyConfirmationToken(request);
            return;
        }

        throw new HonuaAgentSafetyViolation(new HonuaSafetyViolationInfo
        {
            ViolationCode = HonuaSafetyViolationCode.ConfirmationRequired,
            ToolName = request.ToolName,
            Message = $"Mutating tool '{request.ToolName}' requires ConfirmationHandler or ConfirmationToken.",
            Guidance = "Configure ConfirmationHandler or ConfirmationToken on HonuaAgentSafetyPolicy.",
        });
    }

    private void VerifyConfirmationToken(HonuaConfirmationRequest request)
    {
        if (request.ConfirmationToken is { } supplied && FixedTimeEquals(supplied, ConfirmationToken!))
        {
            return;
        }

        throw new HonuaAgentSafetyViolation(new HonuaSafetyViolationInfo
        {
            ViolationCode = HonuaSafetyViolationCode.ConfirmationRejected,
            ToolName = request.ToolName,
            Message = $"Missing or invalid confirmation_token for mutating tool '{request.ToolName}'.",
            Guidance = "Supply the approved confirmation_token from the host confirmation flow.",
        });
    }

    private Dictionary<string, JsonElement> ClampLimits(
        string toolName,
        Dictionary<string, JsonElement> arguments)
    {
        foreach (var key in LimitKeys)
        {
            if (!arguments.TryGetValue(key, out var raw) || raw.ValueKind == JsonValueKind.Null)
            {
                continue;
            }

            if (raw.ValueKind != JsonValueKind.Number || !raw.TryGetInt32(out var parsed) || parsed < 1)
            {
                throw new HonuaAgentSafetyViolation(new HonuaSafetyViolationInfo
                {
                    ViolationCode = HonuaSafetyViolationCode.InvalidArgument,
                    ToolName = toolName,
                    Message = $"Argument '{key}' must be a positive integer.",
                    Guidance = $"Provide an integer between 1 and {MaxFeatures} for '{key}'.",
                });
            }

            if (parsed > MaxFeatures)
            {
                arguments[key] = JsonElement.Parse(MaxFeatures.ToString(CultureInfo.InvariantCulture));
            }
        }

        return arguments;
    }

    private static bool FixedTimeEquals(string left, string right)
    {
        var leftBytes = Encoding.UTF8.GetBytes(left);
        var rightBytes = Encoding.UTF8.GetBytes(right);
        return leftBytes.Length == rightBytes.Length
            && CryptographicOperations.FixedTimeEquals(leftBytes, rightBytes);
    }
}
