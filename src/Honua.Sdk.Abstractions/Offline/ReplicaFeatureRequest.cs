// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

namespace Honua.Sdk.Offline.Abstractions;

/// <summary>Registers a replica for a single existing feature.</summary>
public sealed class ReplicaFeatureRequest
{
    /// <summary>The published feature service identifier.</summary>
    public required string ServiceId { get; init; }

    /// <summary>The name to assign the new replica.</summary>
    public required string ReplicaName { get; init; }

    /// <summary>The service-local layer identifier.</summary>
    public required int LayerId { get; init; }

    /// <summary>The numeric object ID to download.</summary>
    public required long ObjectId { get; init; }

    /// <summary>The published object ID field, an unquoted identifier.</summary>
    public string ObjectIdField { get; init; } = "objectid";
}

/// <summary>The selected feature and generation returned in the same registration response.</summary>
public sealed class ReplicaFeatureSnapshot
{
    /// <summary>The identifier of the registered replica.</summary>
    public required string ReplicaId { get; init; }

    /// <summary>The server generation of the registered baseline.</summary>
    public required long ServerGen { get; init; }

    /// <summary>The selected Esri feature JSON, or null when the snapshot has no matching feature.</summary>
    public string? FeatureJson { get; init; }

    /// <summary>Whether the server reported that the snapshot was truncated.</summary>
    public bool ExceededTransferLimit { get; init; }
}
