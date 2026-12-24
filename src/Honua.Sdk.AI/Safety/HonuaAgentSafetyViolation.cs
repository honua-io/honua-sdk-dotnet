// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Diagnostics.CodeAnalysis;
using System.Net;
using System.Text;
using System.Text.Json;
using Honua.Sdk.Abstractions;
using Honua.Sdk.Abstractions.Authentication;

namespace Honua.Sdk.AI.Safety;

/// <summary>Side-effect category for an agent-callable Honua tool.</summary>
public enum HonuaToolEffect
{
    /// <summary>Read-only query or metadata inspection.</summary>
    Read = 0,

    /// <summary>Direct state mutation.</summary>
    Mutation = 1,

    /// <summary>Asynchronous or compute-bearing server job execution.</summary>
    Job = 2
}

/// <summary>Stable machine-readable classification codes for agent safety refusals.</summary>
public enum HonuaSafetyViolationCode
{
    /// <summary>A mutating or job tool was invoked while <see cref="HonuaAgentSafetyPolicy.AllowMutations"/> is false.</summary>
    MutationDisabled = 0,

    /// <summary>The requested tool is explicitly listed in <see cref="HonuaAgentSafetyPolicy.DeniedTools"/>.</summary>
    ToolDenied = 1,

    /// <summary>The requested tool is absent from <see cref="HonuaAgentSafetyPolicy.AllowedTools"/>.</summary>
    ToolNotAllowed = 2,

    /// <summary>A mutating tool requires a confirmation handler or token, but neither is configured.</summary>
    ConfirmationRequired = 3,

    /// <summary>The configured confirmation handler or token rejected the mutating tool call.</summary>
    ConfirmationRejected = 4,

    /// <summary>The target origin is invalid or absent from <see cref="HonuaAgentSafetyPolicy.AllowedOrigins"/>.</summary>
    OriginNotAllowed = 5,

    /// <summary>The target URL was blocked by scheme, embedded-credential, or private-network SSRF rules.</summary>
    SsrfBlocked = 6,

    /// <summary>The serialized tool response exceeded <see cref="HonuaAgentSafetyPolicy.MaxResponseBytes"/>.</summary>
    ResponseTooLarge = 7,

    /// <summary>A tool argument failed safety validation (for example a non-positive limit).</summary>
    InvalidArgument = 8
}

/// <summary>Extension helpers mapping <see cref="HonuaSafetyViolationCode"/> to canonical cross-SDK codes.</summary>
public static class HonuaSafetyViolationCodeExtensions
{
    /// <summary>Returns the canonical cross-SDK string code (for example <c>agent.safety.mutation_disabled</c>).</summary>
    public static string ToCanonicalCode(this HonuaSafetyViolationCode code) => code switch
    {
        HonuaSafetyViolationCode.MutationDisabled => "agent.safety.mutation_disabled",
        HonuaSafetyViolationCode.ToolDenied => "agent.safety.tool_denied",
        HonuaSafetyViolationCode.ToolNotAllowed => "agent.safety.tool_not_allowed",
        HonuaSafetyViolationCode.ConfirmationRequired => "agent.safety.confirmation_required",
        HonuaSafetyViolationCode.ConfirmationRejected => "agent.safety.confirmation_rejected",
        HonuaSafetyViolationCode.OriginNotAllowed => "agent.safety.origin_not_allowed",
        HonuaSafetyViolationCode.SsrfBlocked => "agent.safety.ssrf_blocked",
        HonuaSafetyViolationCode.ResponseTooLarge => "agent.safety.response_too_large",
        HonuaSafetyViolationCode.InvalidArgument => "agent.safety.invalid_argument",
        _ => "agent.safety.unknown",
    };
}

/// <summary>Structured details carried by <see cref="HonuaAgentSafetyViolation"/>.</summary>
public sealed record HonuaSafetyViolationInfo
{
    /// <summary>Classified violation code.</summary>
    public required HonuaSafetyViolationCode ViolationCode { get; init; }

    /// <summary>Name of the tool that triggered the violation, when applicable.</summary>
    public required string ToolName { get; init; }

    /// <summary>Human-readable explanation of the safety refusal.</summary>
    public required string Message { get; init; }

    /// <summary>Actionable guidance for resolving or adjusting the request.</summary>
    public required string Guidance { get; init; }

    /// <summary>Indicates whether retrying after adjustment may succeed.</summary>
    public bool Retryable { get; init; }

    /// <summary>Optional structured diagnostic attributes (free of raw credentials).</summary>
    public IReadOnlyDictionary<string, string>? Details { get; init; }
}

/// <summary>Deterministic refusal thrown when a tool invocation violates <see cref="HonuaAgentSafetyPolicy"/>.</summary>
[SuppressMessage(
    "Design",
    "CA1032:Implement standard exception constructors",
    Justification = "Safety violations require structured HonuaSafetyViolationInfo context.")]
public sealed class HonuaAgentSafetyViolation : HonuaException
{
    /// <summary>Initializes a new <see cref="HonuaAgentSafetyViolation"/> from structured violation details.</summary>
    public HonuaAgentSafetyViolation(HonuaSafetyViolationInfo info)
        : base((info ?? throw new ArgumentNullException(nameof(info))).Message)
    {
        Info = info;
        ViolationCode = info.ViolationCode;
        Code = info.ViolationCode.ToCanonicalCode();
        ToolName = info.ToolName;
        Guidance = info.Guidance;
        Details = info.Details ?? new Dictionary<string, string>(StringComparer.Ordinal);
        FailureReceipt = new HonuaFailureReceipt
        {
            Kind = info.ViolationCode is HonuaSafetyViolationCode.InvalidArgument or HonuaSafetyViolationCode.ResponseTooLarge
                ? HonuaFailureKind.Validation
                : HonuaFailureKind.Authorization,
            Code = Code,
            Retryable = info.Retryable,
        };
    }

    /// <summary>Structured safety violation metadata.</summary>
    public HonuaSafetyViolationInfo Info { get; }

    /// <summary>Classified safety violation enum value.</summary>
    public HonuaSafetyViolationCode ViolationCode { get; }

    /// <summary>Canonical cross-SDK safety violation string code.</summary>
    public string Code { get; }

    /// <summary>Tool name associated with the refusal.</summary>
    public string ToolName { get; }

    /// <summary>Actionable recovery guidance for the caller or agent.</summary>
    public string Guidance { get; }

    /// <summary>Sanitized diagnostic attributes associated with the refusal.</summary>
    public IReadOnlyDictionary<string, string> Details { get; }

    /// <summary>Normalized failure receipt classifying this safety refusal.</summary>
    public override HonuaFailureReceipt? FailureReceipt { get; }
}

/// <summary>Payload passed to a confirmation delegate before a mutating or job tool executes.</summary>
public sealed record HonuaConfirmationRequest
{
    /// <summary>Canonical name of the mutating tool being invoked.</summary>
    public required string ToolName { get; init; }

    /// <summary>Side-effect category of the tool.</summary>
    public required HonuaToolEffect Effect { get; init; }

    /// <summary>Every argument of the tool call, with the values of credentials masked.</summary>
    public required IReadOnlyDictionary<string, JsonElement> Arguments { get; init; }

    /// <summary>Token that came with the call, for a delegate that issues its own; accept a token for one call only.</summary>
    public string? ConfirmationToken { get; init; }

    /// <summary>Describes this record without the values of its secrets.</summary>
    public override string ToString()
    {
        var text = new StringBuilder("HonuaConfirmationRequest { ");
        (this with { ConfirmationToken = HonuaAuthenticationSupport.RedactSecret(ConfirmationToken) }).PrintMembers(text);
        return text.Append(" }").ToString();
    }
}

/// <summary>Delegate invoked to approve or reject a mutating agent tool call.</summary>
public delegate ValueTask<bool> HonuaConfirmationHandler(
    HonuaConfirmationRequest request,
    CancellationToken cancellationToken);

/// <summary>Delegate resolving a DNS hostname to IP addresses for SSRF validation.</summary>
public delegate ValueTask<IReadOnlyList<IPAddress>> HonuaHostAddressResolver(
    string host,
    CancellationToken cancellationToken);
