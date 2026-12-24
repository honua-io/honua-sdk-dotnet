// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Text;
using System.Text.Json.Serialization;
using Honua.Sdk.Abstractions.Authentication;

namespace Honua.Sdk.GeoServices.Portal.Models;

/// <summary>Request payload for exchanging credentials at <c>POST /sharing/rest/generateToken</c>.</summary>
public sealed record PortalGenerateTokenRequest
{
    /// <summary>Username presented to the Portal token issuer.</summary>
    public required string Username { get; init; }

    /// <summary>Password presented to the Portal token issuer.</summary>
    public required string Password { get; init; }

    /// <summary>Optional binding mode (<c>requestip</c>, <c>ip</c>, or <c>referer</c>); defaults to <c>referer</c> when <see cref="Referer"/> is set and <c>requestip</c> otherwise.</summary>
    public string? Client { get; init; }

    /// <summary>Optional referer URI registered with a referer-bound token; defaults to the portal origin when <see cref="Client"/> is <c>referer</c>.</summary>
    public string? Referer { get; init; }

    /// <summary>Optional requested token lifetime in minutes.</summary>
    public int? ExpirationMinutes { get; init; }

    /// <summary>Describes this record without the values of its secrets.</summary>
    public override string ToString()
    {
        var text = new StringBuilder("PortalGenerateTokenRequest { ");
        (this with { Password = HonuaAuthenticationSupport.RedactSecret(Password) }).PrintMembers(text);
        return text.Append(" }").ToString();
    }
}

/// <summary>Credential returned by <c>POST /sharing/rest/generateToken</c>, preserving <see cref="Expires"/> in Unix milliseconds.</summary>
public sealed record PortalTokenCredential
{
    /// <summary>Opaque Portal token to present on subsequent sharing and GeoServices requests.</summary>
    [JsonPropertyName("token")]
    public required string Token { get; init; }

    /// <summary>Token expiration timestamp in Unix milliseconds, matching the server contract.</summary>
    [JsonPropertyName("expires")]
    public required long Expires { get; init; }

    /// <summary>Whether the issuing server requires TLS transport for the token.</summary>
    [JsonPropertyName("ssl")]
    public bool Ssl { get; init; } = true;

    /// <summary>UTC expiration timestamp converted from <see cref="Expires"/> Unix milliseconds.</summary>
    [JsonIgnore]
    public DateTimeOffset ExpiresAt => DateTimeOffset.FromUnixTimeMilliseconds(Expires);

    /// <summary>Returns a redacted summary that omits the raw token value.</summary>
    public override string ToString() => $"PortalTokenCredential {{ Expires = {Expires}, Ssl = {Ssl} }}";
}
