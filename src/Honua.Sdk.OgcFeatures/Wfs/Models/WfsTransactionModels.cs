// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Diagnostics.CodeAnalysis;
using System.Text.Json;

namespace Honua.Sdk.OgcFeatures.Wfs.Models;

/// <summary>WFS 2.0 Transaction request containing one or more Insert, Update, or Delete operations.</summary>
public sealed record WfsTransactionRequest
{
    /// <summary>Ordered list of transaction operations to submit.</summary>
    public IReadOnlyList<WfsTransactionOperation> Operations { get; init; } = [];

    /// <summary>Whether the server should roll back the entire transaction if any operation fails (default: <c>true</c>).</summary>
    public bool RollbackOnFailure { get; init; } = true;

    /// <summary>Optional WFS lock release action (<c>ALL</c> or <c>SOME</c>).</summary>
    public string? ReleaseAction { get; init; }

    /// <summary>Optional default SRS name applied to transaction geometries when not specified per operation.</summary>
    public string? SrsName { get; init; }

    /// <summary>Namespace prefix emitted for feature elements inside Insert operations.</summary>
    public string FeatureNamespacePrefix { get; init; } = Parsing.WfsTransactionXmlBuilder.DefaultNamespacePrefix;

    /// <summary>Namespace URI bound to <see cref="FeatureNamespacePrefix"/>.</summary>
    [SuppressMessage("Design", "CA1056:URI-like properties should not be strings", Justification = "XML namespace identifiers are opaque strings in WFS-T.")]
    public string FeatureNamespaceUri { get; init; } = "http://honua.io/wfs";
}

/// <summary>Base class for typed WFS-T 2.0 transaction operations.</summary>
public abstract record WfsTransactionOperation
{
    /// <summary>Target feature type name.</summary>
    public required string TypeName { get; init; }

    /// <summary>Optional client-assigned handle echoed in server transaction results.</summary>
    public string? Handle { get; init; }
}

/// <summary>WFS-T <c>Insert</c> operation creating a new feature.</summary>
public sealed record WfsInsertOperation : WfsTransactionOperation
{
    /// <summary>Feature attribute values keyed by property name.</summary>
    public IReadOnlyDictionary<string, JsonElement> Properties { get; init; } = new Dictionary<string, JsonElement>();

    /// <summary>Optional GeoJSON geometry serialized to GML 3.2 for insertion.</summary>
    public GeoJsonGeometry? Geometry { get; init; }

    /// <summary>Geometry element name used when <see cref="Geometry"/> is provided.</summary>
    public string GeometryPropertyName { get; init; } = "geom";

    /// <summary>Optional SRS name overriding the transaction-level SRS for this insert.</summary>
    public string? SrsName { get; init; }
}

/// <summary>WFS-T <c>Update</c> operation modifying matching features.</summary>
public sealed record WfsUpdateOperation : WfsTransactionOperation
{
    /// <summary>Property assignments to apply to matched features.</summary>
    public IReadOnlyDictionary<string, JsonElement> Properties { get; init; } = new Dictionary<string, JsonElement>();

    /// <summary>Optional replacement GeoJSON geometry serialized to GML 3.2.</summary>
    public GeoJsonGeometry? Geometry { get; init; }

    /// <summary>Geometry property name used when <see cref="Geometry"/> is provided.</summary>
    public string GeometryPropertyName { get; init; } = "geom";

    internal bool ClearsGeometry { get; init; }

    /// <summary>Optional FES 2.0 <c>ResourceId</c> targeting a single feature by identifier.</summary>
    public string? ResourceId { get; init; }

    /// <summary>Optional raw FES 2.0 <c>&lt;fes:Filter&gt;</c> XML fragment selecting features to update.</summary>
    public string? FilterXml { get; init; }

    /// <summary>Optional SRS name overriding the transaction-level SRS for this update.</summary>
    public string? SrsName { get; init; }
}

/// <summary>WFS-T <c>Delete</c> operation removing matching features.</summary>
public sealed record WfsDeleteOperation : WfsTransactionOperation
{
    /// <summary>Optional FES 2.0 <c>ResourceId</c> targeting a single feature by identifier.</summary>
    public string? ResourceId { get; init; }

    /// <summary>Optional raw FES 2.0 <c>&lt;fes:Filter&gt;</c> XML fragment selecting features to delete.</summary>
    public string? FilterXml { get; init; }
}

/// <summary>Feature identifier returned in <c>InsertResults</c> or <c>ReplaceResults</c>.</summary>
public sealed record WfsTransactionFeatureResult
{
    /// <summary>Server-assigned FES <c>ResourceId</c> (<c>rid</c>).</summary>
    public string ResourceId { get; init; } = string.Empty;

    /// <summary>Optional handle echoed from the originating transaction operation.</summary>
    public string? Handle { get; init; }
}

/// <summary>Tri-state commit disposition for a best-effort WFS-T operation receipt.</summary>
public enum WfsTransactionCommitState
{
    /// <summary>The operation was confirmed committed by the server.</summary>
    Committed = 0,

    /// <summary>The operation was rejected and did not commit.</summary>
    Rejected = 1,

    /// <summary>Commit acknowledgement was lost; callers must inspect state before retrying.</summary>
    Unknown = 2,
}

/// <summary>Per-operation receipt from a best-effort (<c>rollbackOnFailure="false"</c>) WFS-T response.</summary>
public sealed record WfsTransactionOperationReceipt
{
    /// <summary>Zero-based or server-assigned sequence position of the operation.</summary>
    public int Sequence { get; init; }

    /// <summary>Operation action name (for example <c>Insert</c>, <c>Update</c>, or <c>Delete</c>).</summary>
    public string Action { get; init; } = string.Empty;

    /// <summary>Commit disposition reported by the server.</summary>
    public WfsTransactionCommitState CommitState { get; init; }

    /// <summary>Optional operation handle echoed by the server.</summary>
    public string? Handle { get; init; }

    /// <summary>Affected feature <c>ResourceId</c>, when supplied by the server.</summary>
    public string? ResourceId { get; init; }

    /// <summary>Sanitized error message when the operation did not commit.</summary>
    public string? ErrorMessage { get; init; }
}

/// <summary>Parsed WFS 2.0 <c>TransactionResponse</c> summary, feature IDs, and optional per-operation receipts.</summary>
public sealed record WfsTransactionResponse
{
    /// <summary>Total features inserted by the transaction.</summary>
    public int TotalInserted { get; init; }

    /// <summary>Total features updated by the transaction.</summary>
    public int TotalUpdated { get; init; }

    /// <summary>Total features replaced by the transaction.</summary>
    public int TotalReplaced { get; init; }

    /// <summary>Total features deleted by the transaction.</summary>
    public int TotalDeleted { get; init; }

    /// <summary>Feature IDs returned under <c>wfs:InsertResults</c>.</summary>
    public IReadOnlyList<WfsTransactionFeatureResult> InsertedFeatures { get; init; } = [];

    /// <summary>Feature IDs returned under <c>wfs:ReplaceResults</c>.</summary>
    public IReadOnlyList<WfsTransactionFeatureResult> ReplacedFeatures { get; init; } = [];

    /// <summary>Per-operation receipts from <c>honua:OperationResults</c> when partial failures occur.</summary>
    public IReadOnlyList<WfsTransactionOperationReceipt> OperationResults { get; init; } = [];

    internal int? ReportedInserted { get; init; }

    internal int? ReportedUpdatedOrReplaced { get; init; }

    internal int? ReportedDeleted { get; init; }
}
