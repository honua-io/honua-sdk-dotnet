// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

namespace Honua.Sdk.Admin.Models;

/// <summary>Parameters for creating an administrative API key.</summary>
public sealed class CreateAdminApiKeyRequest
{
    /// <summary>Display name.</summary>
    public required string Name { get; init; }

    /// <summary>Permission grants.</summary>
    public IReadOnlyList<string> Permissions { get; init; } = [];

    /// <summary>Key kind, "standard" or "agent"; omitted, the server derives it from the grants and the caller.</summary>
    public string? Kind { get; init; }

    /// <summary>Optional expiration time.</summary>
    public DateTimeOffset? ExpiresAt { get; init; }

    /// <summary>Optional allowed referrer patterns.</summary>
    public IReadOnlyList<string>? AllowedReferrers { get; init; }

    /// <summary>Optional allowed IP ranges.</summary>
    public IReadOnlyList<string>? AllowedIpRanges { get; init; }
}

/// <summary>API-key metadata without the secret.</summary>
public sealed class AdminApiKeyResponse
{
    /// <summary>Key identifier.</summary>
    public Guid Id { get; init; }

    /// <summary>Display name.</summary>
    public required string Name { get; init; }

    /// <summary>Non-secret key prefix.</summary>
    public required string KeyPrefix { get; init; }

    /// <summary>Key kind, "standard" or "agent".</summary>
    public string Kind { get; init; } = AdminApiKeyKinds.Standard;

    /// <summary>Permission grants.</summary>
    public IReadOnlyList<string> Permissions { get; init; } = [];

    /// <summary>Key status.</summary>
    public required string Status { get; init; }

    /// <summary>Creation time.</summary>
    public DateTimeOffset CreatedAt { get; init; }

    /// <summary>Last update time.</summary>
    public DateTimeOffset UpdatedAt { get; init; }

    /// <summary>Expiration time.</summary>
    public DateTimeOffset? ExpiresAt { get; init; }

    /// <summary>Last authentication time.</summary>
    public DateTimeOffset? LastUsedAt { get; init; }

    /// <summary>Last rotation time.</summary>
    public DateTimeOffset? RotatedAt { get; init; }

    /// <summary>Revocation time.</summary>
    public DateTimeOffset? RevokedAt { get; init; }

    /// <summary>Creating operator.</summary>
    public string? CreatedBy { get; init; }

    /// <summary>Allowed referrer patterns.</summary>
    public IReadOnlyList<string>? AllowedReferrers { get; init; }

    /// <summary>Allowed IP ranges.</summary>
    public IReadOnlyList<string>? AllowedIpRanges { get; init; }
}

/// <summary>Replacement referrer and IP restrictions; an omitted or empty list clears that restriction.</summary>
public sealed class UpdateAdminApiKeyRestrictionsRequest
{
    /// <summary>Allowed referrer patterns.</summary>
    public IReadOnlyList<string>? AllowedReferrers { get; init; }

    /// <summary>Allowed IP ranges.</summary>
    public IReadOnlyList<string>? AllowedIpRanges { get; init; }
}

/// <summary>The kind, permissions and authentication state the server applies to an API key.</summary>
public sealed class AdminApiKeyEffectivePermissionsResponse
{
    /// <summary>Key identifier.</summary>
    public Guid Id { get; init; }

    /// <summary>Display name.</summary>
    public required string Name { get; init; }

    /// <summary>Key status.</summary>
    public required string Status { get; init; }

    /// <summary>Key kind, "standard" or "agent".</summary>
    public string Kind { get; init; } = AdminApiKeyKinds.Standard;

    /// <summary>Permission grants.</summary>
    public IReadOnlyList<string> Permissions { get; init; } = [];

    /// <summary>Whether the key can authenticate now.</summary>
    public bool CanAuthenticate { get; init; }
}

/// <summary>API-key kinds the server issues.</summary>
public static class AdminApiKeyKinds
{
    /// <summary>A key whose grants decide what it may do.</summary>
    public const string Standard = "standard";

    /// <summary>A key issued to an agent; it always carries the agent grant.</summary>
    public const string Agent = "agent";
}

/// <summary>Creation result containing the secret returned once by the server.</summary>
public sealed class AdminApiKeySecretResponse
{
    /// <summary>Created key metadata.</summary>
    public required AdminApiKeyResponse ApiKey { get; init; }

    /// <summary>Secret key; keep it out of logs and diagnostics.</summary>
    public required string Key { get; init; }
}

