// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Net;
using System.Diagnostics.CodeAnalysis;
using System.Text;
using System.Text.Json.Serialization;
using Honua.Sdk.Abstractions.Authentication;

namespace Honua.Sdk.Abstractions.Auth;

/// <summary>Authenticated workflow actor session returned by <c>GET api/v1/auth/session</c>.</summary>
public sealed record HonuaAuthenticatedActorSession
{
    /// <summary>Canonical durable actor identifier used for workflow assignment.</summary>
    public required string ActorId { get; init; }

    /// <summary>Optional opaque server-verified individual actor identifier, omitted for service and API-key credentials.</summary>
    public string? PersonalActorId { get; init; }

    /// <summary>Deduplicated role and group claims returned by the server for this session.</summary>
    public IReadOnlyList<string> Roles { get; init; } = [];

    /// <summary>Indicates whether the server verified an individual actor identifier for this session.</summary>
    [JsonIgnore]
    public bool HasPersonalActor => !string.IsNullOrWhiteSpace(PersonalActorId);

    /// <summary>Determines value equality including sequence-equal role claims.</summary>
    public bool Equals(HonuaAuthenticatedActorSession? other)
        => other is not null
            && string.Equals(ActorId, other.ActorId, StringComparison.Ordinal)
            && string.Equals(PersonalActorId, other.PersonalActorId, StringComparison.Ordinal)
            && (Roles ?? []).SequenceEqual(other.Roles ?? [], StringComparer.Ordinal);

    /// <summary>Returns a hash code combining actor identifiers and role claims.</summary>
    public override int GetHashCode()
    {
        var hash = new HashCode();
        hash.Add(ActorId, StringComparer.Ordinal);
        hash.Add(PersonalActorId, StringComparer.Ordinal);
        foreach (var role in Roles ?? [])
        {
            hash.Add(role, StringComparer.Ordinal);
        }

        return hash.ToHashCode();
    }
}

/// <summary>Optional per-request credential overrides for querying the authenticated actor session.</summary>
public sealed record HonuaActorSessionRequest
{
    /// <summary>Optional bearer access token overriding the HTTP client default authorization header.</summary>
    public string? AccessToken { get; init; }

    /// <summary>Authorization header scheme used with <see cref="AccessToken"/>, defaulting to <c>Bearer</c>.</summary>
    public string TokenScheme { get; init; } = "Bearer";

    /// <summary>Describes this record without the values of its secrets.</summary>
    public override string ToString()
    {
        var text = new StringBuilder("HonuaActorSessionRequest { ");
        (this with { AccessToken = HonuaAuthenticationSupport.RedactSecret(AccessToken) }).PrintMembers(text);
        return text.Append(" }").ToString();
    }
}

/// <summary>Classification of an authenticated actor session lookup.</summary>
public enum HonuaActorSessionStatus
{
    /// <summary>The server verified the session and returned a valid actor projection.</summary>
    Verified = 0,

    /// <summary>The server rejected the credential as missing, expired, or invalid (HTTP 401).</summary>
    Unauthorized = 1,

    /// <summary>The credential does not represent a durable authenticated actor (HTTP 403).</summary>
    Forbidden = 2,

    /// <summary>The endpoint was unavailable, returned an unexpected status, or failed on the network.</summary>
    Unavailable = 3,

    /// <summary>The endpoint returned HTTP 2xx with a malformed or incomplete session payload.</summary>
    MalformedResponse = 4
}

/// <summary>Structured result of a non-throwing authenticated actor session lookup.</summary>
public sealed record HonuaActorSessionOutcome
{
    /// <summary>Classified lookup status.</summary>
    public required HonuaActorSessionStatus Status { get; init; }

    /// <summary>Verified actor session when <see cref="Status"/> is <see cref="HonuaActorSessionStatus.Verified"/>.</summary>
    public HonuaAuthenticatedActorSession? Session { get; init; }

    /// <summary>HTTP transport status code when an HTTP response was received.</summary>
    public int? HttpStatus { get; init; }

    /// <summary>Diagnostic summary explaining a non-verified outcome.</summary>
    public string? Message { get; init; }

    /// <summary>Normalized failure receipt when the server returned an error response.</summary>
    public HonuaFailureReceipt? FailureReceipt { get; init; }

    internal string? ResponseBody { get; init; }

    /// <summary>Indicates whether the lookup produced a verified actor session.</summary>
    public bool IsVerified => Status == HonuaActorSessionStatus.Verified && Session is not null;
}

/// <summary>Exception thrown when querying the authenticated actor session fails.</summary>
[SuppressMessage(
    "Design",
    "CA1032:Implement standard exception constructors",
    Justification = "Actor session failures carry a classified status and optional HTTP receipt.")]
public sealed class HonuaActorSessionApiException : HonuaHttpException
{
    /// <summary>Initializes a new <see cref="HonuaActorSessionApiException"/> from a classified lookup failure.</summary>
    public HonuaActorSessionApiException(HonuaActorSessionOutcome outcome, Exception? innerException = null)
        : base(
            (outcome ?? throw new ArgumentNullException(nameof(outcome))).Message ?? "Failed to resolve the authenticated actor session.",
            CreateFailure(outcome, innerException))
    {
        Status = outcome.Status;
    }

    /// <summary>Classified failure status for this actor session request.</summary>
    public HonuaActorSessionStatus Status { get; }

    private static HonuaHttpFailure CreateFailure(HonuaActorSessionOutcome outcome, Exception? innerException) => new()
    {
        StatusCode = outcome.Status == HonuaActorSessionStatus.MalformedResponse
            ? null
            : (HttpStatusCode?)outcome.HttpStatus,
        Receipt = outcome.FailureReceipt ?? CreateFallbackReceipt(outcome),
        ResponseBody = outcome.ResponseBody,
        InnerException = innerException,
    };

    private static HonuaFailureReceipt CreateFallbackReceipt(HonuaActorSessionOutcome outcome)
    {
        var (kind, code) = outcome.Status switch
        {
            HonuaActorSessionStatus.Unauthorized => (HonuaFailureKind.Authentication, "actor_session_unauthorized"),
            HonuaActorSessionStatus.Forbidden => (HonuaFailureKind.Authorization, "actor_session_forbidden"),
            HonuaActorSessionStatus.MalformedResponse => (HonuaFailureKind.InvalidResponse, "actor_session_malformed"),
            _ => (HonuaFailureKind.Unavailable, "actor_session_unavailable"),
        };
        return HonuaFailureReceiptFactory.FromClientFailure(kind, code, outcome.HttpStatus);
    }
}

[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(HonuaAuthenticatedActorSession))]
internal sealed partial class HonuaActorSessionJsonContext : JsonSerializerContext;
