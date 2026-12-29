// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Text;
using System.Text.Json.Serialization;
using Honua.Sdk.Abstractions.Authentication;
using Honua.Sdk.Abstractions.Serialization;

namespace Honua.Sdk.Abstractions.Console.Share;

/// <summary>What an embed of Console content shows. Mirrors the server <c>consoleEmbedAudience</c> contract.</summary>
[JsonConverter(typeof(HonuaStringEnumConverter<HonuaEmbedAudience>))]
public enum HonuaEmbedAudience
{
    /// <summary>A value this SDK version does not know, or no value.</summary>
    Unknown,

    /// <summary>The Map alone.</summary>
    [JsonStringEnumMemberName("map")]
    Map,

    /// <summary>The whole content page.</summary>
    [JsonStringEnumMemberName("content")]
    Content,
}

/// <summary>Who can reach Console content, through which links and embeds, and what the caller may change.</summary>
public sealed record HonuaShareDetail
{
    /// <summary>Console content identifier.</summary>
    [JsonPropertyName("itemId")]
    public required string ItemId { get; init; }

    /// <summary>Console content name.</summary>
    [JsonPropertyName("itemName")]
    public required string ItemName { get; init; }

    /// <summary>Console content title, when it has one.</summary>
    [JsonPropertyName("itemTitle")]
    public string? ItemTitle { get; init; }

    /// <summary>Category of the Console content.</summary>
    [JsonPropertyName("itemType")]
    public HonuaConsoleContentKind ItemType { get; init; }

    /// <summary>Identifier of the owning principal.</summary>
    [JsonPropertyName("ownerId")]
    public string? OwnerId { get; init; }

    /// <summary>Who can reach the content now.</summary>
    [JsonPropertyName("accessTier")]
    public HonuaConsoleShareAccessTier AccessTier { get; init; }

    /// <summary>Whether a public link reaches the content now.</summary>
    [JsonPropertyName("publicLinkEnabled")]
    public bool PublicLinkEnabled { get; init; }

    /// <summary>Public links of the content, without their secret token values.</summary>
    [JsonPropertyName("publicLinkTokens")]
    public IReadOnlyList<HonuaPublicLink> PublicLinks { get; init; } = [];

    /// <summary>Whether the content can be embedded.</summary>
    [JsonPropertyName("embedEnabled")]
    public bool EmbedEnabled { get; init; }

    /// <summary>What an embed shows, when embedding is enabled.</summary>
    [JsonPropertyName("embedAudience")]
    public HonuaEmbedAudience? EmbedAudience { get; init; }

    /// <summary>Whether the content may be published as open data.</summary>
    [JsonPropertyName("openDataEligible")]
    public bool OpenDataEligible { get; init; }

    /// <summary>Actions the caller may take on the content, as the server names them.</summary>
    [JsonPropertyName("callerPermissions")]
    public IReadOnlyList<string> CallerPermissions { get; init; } = [];

    /// <summary>Whether someone who is not signed in can reach the content.</summary>
    [JsonPropertyName("anonymousEligible")]
    public bool AnonymousEligible { get; init; }

    /// <summary>Addresses of the content by endpoint name.</summary>
    [JsonPropertyName("endpoints")]
    public IReadOnlyDictionary<string, string> Endpoints { get; init; } = new Dictionary<string, string>();

    /// <summary>Time of the last access change, in UTC.</summary>
    [JsonPropertyName("updatedAt")]
    public DateTimeOffset? UpdatedAt { get; init; }

    /// <summary>Identifier of the principal that last changed access.</summary>
    [JsonPropertyName("updatedById")]
    public string? UpdatedById { get; init; }
}

/// <summary>A change of who can reach Console content.</summary>
public sealed record HonuaShareAccessUpdate
{
    /// <summary>Who may reach the content after the change.</summary>
    [JsonPropertyName("accessTier")]
    public required HonuaConsoleShareAccessTier AccessTier { get; init; }

    /// <summary>Whether to make the change although a dependency is not shared with the same audience.</summary>
    [JsonPropertyName("allowDependencyConflicts")]
    public bool AllowDependencyConflicts { get; init; }
}

/// <summary>Whether everything Console content depends on can be shared with an audience.</summary>
public sealed record HonuaShareDependencyClosure
{
    /// <summary>Console content identifier.</summary>
    [JsonPropertyName("itemId")]
    public required string ItemId { get; init; }

    /// <summary>The audience the answer is about.</summary>
    [JsonPropertyName("targetTier")]
    public HonuaConsoleShareAccessTier TargetTier { get; init; }

    /// <summary>Whether no dependency blocks sharing with that audience.</summary>
    [JsonPropertyName("isCompatible")]
    public required bool IsCompatible { get; init; }

    /// <summary>Dependencies that block sharing with that audience.</summary>
    [JsonPropertyName("conflicts")]
    public IReadOnlyList<HonuaShareDependencyConflict> Conflicts { get; init; } = [];
}

/// <summary>A dependency that blocks sharing Console content with an audience.</summary>
public sealed record HonuaShareDependencyConflict
{
    /// <summary>Identifier of the blocking Console content.</summary>
    [JsonPropertyName("itemId")]
    public required string ItemId { get; init; }

    /// <summary>Category of the blocking Console content.</summary>
    [JsonPropertyName("itemType")]
    public HonuaConsoleContentKind? ItemType { get; init; }

    /// <summary>Name of the blocking Console content.</summary>
    [JsonPropertyName("itemName")]
    public string? ItemName { get; init; }

    /// <summary>Why the dependency blocks sharing.</summary>
    [JsonPropertyName("blockingReason")]
    public required string BlockingReason { get; init; }
}

/// <summary>A public link to Console content.</summary>
public sealed record HonuaPublicLink
{
    /// <summary>Identifier that revokes the link.</summary>
    [JsonPropertyName("tokenId")]
    public required string TokenId { get; init; }

    /// <summary>Secret token of the link. The server returns it once, when it creates the link.</summary>
    [JsonPropertyName("token")]
    public string? Token { get; init; }

    /// <summary>Console content the link reaches.</summary>
    [JsonPropertyName("itemId")]
    public required string ItemId { get; init; }

    /// <summary>Creation time, in UTC.</summary>
    [JsonPropertyName("createdAt")]
    public DateTimeOffset CreatedAt { get; init; }

    /// <summary>Time the link stops working, in UTC.</summary>
    [JsonPropertyName("expiresAt")]
    public DateTimeOffset? ExpiresAt { get; init; }

    /// <summary>Identifier of the principal that created the link.</summary>
    [JsonPropertyName("createdById")]
    public string? CreatedById { get; init; }

    /// <summary>Whether the link has expired or was revoked.</summary>
    [JsonPropertyName("isExpired")]
    public bool IsExpired { get; init; }

    /// <summary>Describes this record without the values of its secrets.</summary>
    public override string ToString()
    {
        var text = new StringBuilder("HonuaPublicLink { ");
        (this with { Token = HonuaAuthenticationSupport.RedactSecret(Token) }).PrintMembers(text);
        return text.Append(" }").ToString();
    }
}

/// <summary>A new public link to Console content.</summary>
public sealed record HonuaPublicLinkRequest
{
    /// <summary>Time the link stops working, in UTC. The server allows at most 365 days and uses 30 days when it is not set.</summary>
    [JsonPropertyName("expiresAt")]
    public DateTimeOffset? ExpiresAt { get; init; }
}

/// <summary>A change of whether and how Console content can be embedded.</summary>
public sealed record HonuaEmbedUpdate
{
    /// <summary>Whether the content can be embedded.</summary>
    [JsonPropertyName("enabled")]
    public required bool Enabled { get; init; }

    /// <summary>What an embed shows. Required to enable embedding.</summary>
    [JsonPropertyName("audience")]
    public HonuaEmbedAudience? Audience { get; init; }

    /// <summary>Whether to enable embedding although a dependency is not shared publicly.</summary>
    [JsonPropertyName("allowDependencyConflicts")]
    public bool AllowDependencyConflicts { get; init; }
}

/// <summary>A token that lets a page embed Console content until it expires.</summary>
public sealed record HonuaEmbedToken
{
    /// <summary>Embed token identifier.</summary>
    [JsonPropertyName("tokenId")]
    public required string TokenId { get; init; }

    /// <summary>Secret token value. The server returns it once, when it creates the token.</summary>
    [JsonPropertyName("token")]
    public string? Token { get; init; }

    /// <summary>Console content the token embeds.</summary>
    [JsonPropertyName("itemId")]
    public required string ItemId { get; init; }

    /// <summary>What the embed shows.</summary>
    [JsonPropertyName("audience")]
    public HonuaEmbedAudience Audience { get; init; }

    /// <summary>Creation time, in UTC.</summary>
    [JsonPropertyName("createdAt")]
    public DateTimeOffset CreatedAt { get; init; }

    /// <summary>Time the token stops working, in UTC.</summary>
    [JsonPropertyName("expiresAt")]
    public DateTimeOffset ExpiresAt { get; init; }

    /// <summary>Identifier of the principal that created the token.</summary>
    [JsonPropertyName("createdById")]
    public string? CreatedById { get; init; }

    /// <summary>Whether the token has expired or was revoked.</summary>
    [JsonPropertyName("isExpired")]
    public bool IsExpired { get; init; }

    /// <summary>Describes this record without the values of its secrets.</summary>
    public override string ToString()
    {
        var text = new StringBuilder("HonuaEmbedToken { ");
        (this with { Token = HonuaAuthenticationSupport.RedactSecret(Token) }).PrintMembers(text);
        return text.Append(" }").ToString();
    }
}

/// <summary>A new embed token for Console content.</summary>
public sealed record HonuaEmbedTokenRequest
{
    /// <summary>What the embed shows. It must match the audience embedding is enabled for.</summary>
    [JsonPropertyName("audience")]
    public required HonuaEmbedAudience Audience { get; init; }

    /// <summary>Lifetime in seconds, from 1 to 86400. The server uses 3600 when it is not set.</summary>
    [JsonPropertyName("ttlSeconds")]
    public int? TtlSeconds { get; init; }
}
