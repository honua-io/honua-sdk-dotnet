// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Honua.Sdk.Abstractions;
using Honua.Sdk.AI.Internal;
using Honua.Sdk.AI.Models;

namespace Honua.Sdk.AI.Safety;

/// <summary>Guardrails applied before and after every Honua AI agent tool invocation; read-only by default.</summary>
public sealed partial class HonuaAgentSafetyPolicy
{
    internal const string ConfirmationTokenArgument = "confirmation_token";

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

    /// <summary>Resolves host names when their addresses are checked; defaults to the system resolver.</summary>
    public HonuaHostAddressResolver? HostAddressResolver { get; init; }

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

    /// <summary>Authorizes a tool invocation and returns sanitized, limit-clamped arguments.</summary>
    public async ValueTask<IReadOnlyDictionary<string, JsonElement>> AuthorizeAsync(
        HonuaToolSpec spec,
        IReadOnlyDictionary<string, JsonElement> arguments,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(spec);
        ArgumentNullException.ThrowIfNull(arguments);

        RequirePermitted(spec);
        string? providedToken = null;
        var cleaned = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
        foreach (var (key, value) in arguments)
        {
            if (string.Equals(key, ConfirmationTokenArgument, StringComparison.Ordinal))
            {
                if (value.ValueKind == JsonValueKind.String)
                {
                    providedToken = value.GetString();
                }

                continue;
            }

            cleaned[key] = value;
        }

        if (IsMutating(spec) && RequireConfirmationForMutations)
        {
            var confirmationRequest = new HonuaConfirmationRequest
            {
                ToolName = spec.Name,
                Effect = spec.Effect,
                Arguments = HonuaJsonSanitizer.MaskArguments(cleaned),
                ConfirmationToken = providedToken,
            };
            await VerifyConfirmationAsync(confirmationRequest, cancellationToken).ConfigureAwait(false);
        }

        // A write runs with the arguments that were approved, and a number in them is not a row limit.
        return IsMutating(spec) ? cleaned : ClampLimits(spec.Name, cleaned);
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
                Guidance = "Narrow the query using a selective where clause, fewer fields, or a smaller limit.",
                Details = new Dictionary<string, string>(StringComparer.Ordinal)
                {
                    ["response_bytes"] = bytes.ToString(CultureInfo.InvariantCulture),
                    ["max_response_bytes"] = MaxResponseBytes.ToString(CultureInfo.InvariantCulture),
                },
            });
        }

        return bytes;
    }

    // A finished write is never reported as a failure, because an agent would repeat it.
    internal JsonElement? ReplaceOversizedAnswer(HonuaToolSpec spec, JsonElement payload)
    {
        var bytes = HonuaJsonSanitizer.MeasureJsonBytes(payload);
        if (!IsMutating(spec) || bytes <= MaxResponseBytes)
        {
            EnforceResponseBudget(spec.Name, payload);
            return null;
        }

        var failed = payload.ValueKind == JsonValueKind.Object
            && payload.TryGetProperty("isError", out var isError)
            && isError.ValueKind == JsonValueKind.True;
        var note = new OmittedResponsePayload
        {
            IsError = failed ? true : null,
            ResponseOmitted = true,
            Message = failed
                ? $"The call failed, and its answer of {bytes} bytes is over the limit of {MaxResponseBytes} bytes."
                : $"The call finished. Its answer of {bytes} bytes is over the limit of {MaxResponseBytes} bytes and was left out. Do not repeat the call.",
            JobId = ShortText(payload, "jobId"),
            Status = ShortText(payload, "status"),
        };
        return JsonSerializer.SerializeToElement(note, HonuaAgentJsonContext.Default.OmittedResponsePayload);
    }

    private static string? ShortText(JsonElement payload, string member)
        => payload.ValueKind == JsonValueKind.Object
            && payload.TryGetProperty(member, out var value)
            && value.ValueKind == JsonValueKind.String
            && value.GetString() is { Length: <= 200 } text
                ? text
                : null;

    /// <summary>Recursively strips sensitive credential keys and scrubs embedded secrets from JSON string values.</summary>
    public static JsonElement SanitizeJsonElement(JsonElement value) => HonuaJsonSanitizer.SanitizeElement(value);

    /// <summary>Creates a primary HTTP handler that follows no redirects and connects only to addresses this policy permits.</summary>
    public HttpMessageHandler CreateHttpHandler()
    {
        var handler = HonuaHttpHandlerDefaults.CreateNoRedirectPrimaryHandler();
        if (!AllowPrivateNetworks && handler is SocketsHttpHandler socketsHandler)
        {
            socketsHandler.UseProxy = false;
            socketsHandler.ConnectCallback = ConnectToPublicAddressAsync;
        }

        return handler;
    }

    internal int? FindLoweredLimit(HonuaToolSpec spec, IReadOnlyDictionary<string, JsonElement> requested)
        => !IsMutating(spec) && LimitKeys.Any(key => requested.TryGetValue(key, out var value)
            && TryReadLimit(value, out var limit)
            && limit > MaxFeatures)
            ? MaxFeatures
            : null;

    private static bool IsMutating(HonuaToolSpec spec)
        => spec.IsMutating || spec.Effect != HonuaToolEffect.Read;

    internal void RequirePermitted(HonuaToolSpec spec)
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

        if (IsMutating(spec) && !AllowMutations)
        {
            throw new HonuaAgentSafetyViolation(new HonuaSafetyViolationInfo
            {
                ViolationCode = HonuaSafetyViolationCode.MutationDisabled,
                ToolName = spec.Name,
                Message = $"Tool '{spec.Name}' is mutating while AllowMutations is false.",
                Guidance = "Enable AllowMutations = true with a confirmation handler or token on HonuaAgentSafetyPolicy.",
            });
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

            if (!TryReadLimit(raw, out var parsed))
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

    private static bool TryReadLimit(JsonElement value, out double limit)
    {
        limit = 0;
        return value.ValueKind == JsonValueKind.Number
            && value.TryGetDouble(out limit)
            && double.IsInteger(limit)
            && limit >= 1;
    }

    private static bool FixedTimeEquals(string left, string right)
    {
        var leftBytes = Encoding.UTF8.GetBytes(left);
        var rightBytes = Encoding.UTF8.GetBytes(right);
        return leftBytes.Length == rightBytes.Length
            && CryptographicOperations.FixedTimeEquals(leftBytes, rightBytes);
    }
}
