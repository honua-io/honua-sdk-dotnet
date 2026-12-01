// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Diagnostics.CodeAnalysis;
using System.Text.Json.Serialization;

namespace Honua.Sdk.GeoServices.VersionManagement;

/// <summary>Automatic conflict resolution policy used during branch reconcile.</summary>
public enum VersionReconcilePolicy
{
    /// <summary>Leave all conflicts pending for manual inspection and resolution.</summary>
    None,

    /// <summary>Resolve conflicts using the most recent edit timestamp.</summary>
    LastWriteWins,

    /// <summary>Favor edits from the branch version over DEFAULT.</summary>
    VersionWins,

    /// <summary>Favor edits from DEFAULT over the branch version.</summary>
    DefaultWins,
}

/// <summary>Granularity for detecting conflicts during reconcile.</summary>
public enum VersionConflictDetection
{
    /// <summary>Detect conflicts per modified attribute.</summary>
    ByAttribute,

    /// <summary>Detect conflicts at the whole-feature object level.</summary>
    ByObject,
}

/// <summary>Manual resolution choice for an individual branch conflict.</summary>
public enum VersionConflictResolutionChoice
{
    /// <summary>Keep the branch version's state.</summary>
    TakeVersion,

    /// <summary>Keep the DEFAULT branch's state.</summary>
    TakeDefault,

    /// <summary>Revert to the common-ancestor base state.</summary>
    TakeBase,
}

/// <summary>Options for reconciling a branch version against DEFAULT.</summary>
public sealed record ReconcileVersionRequest
{
    /// <summary>Conflict resolution policy applied during reconcile.</summary>
    public VersionReconcilePolicy? ConflictResolution { get; init; }

    /// <summary>Conflict detection granularity.</summary>
    public VersionConflictDetection? ConflictDetection { get; init; }

    /// <summary>When <c>true</c>, forces manual conflict review without auto-resolution.</summary>
    public bool AbortIfConflicts { get; init; }

    /// <summary>When <c>true</c>, posts changes onto DEFAULT immediately if reconcile completes without conflicts.</summary>
    public bool WithPost { get; init; }
}

/// <summary>Single attribute difference across base, DEFAULT, and branch versions.</summary>
public sealed class VersionConflictFieldDiffInfo
{
    /// <summary>Attribute field name.</summary>
    [JsonPropertyName("name")]
    public string Name { get; init; } = string.Empty;

    /// <summary>Common-ancestor value, if known.</summary>
    [JsonPropertyName("base")]
    public string? Base { get; init; }

    /// <summary>DEFAULT branch value, if present.</summary>
    [JsonPropertyName("default")]
    public string? Default { get; init; }

    /// <summary>Edit branch value, if present.</summary>
    [JsonPropertyName("version")]
    public string? Version { get; init; }
}

/// <summary>Pending conflict record reported during reconcile or conflict inspection.</summary>
public sealed class VersionConflictInfo
{
    /// <summary>Layer identifier containing the conflicting feature.</summary>
    [JsonPropertyName("layerId")]
    public int LayerId { get; init; }

    /// <summary>Object identifier of the conflicting feature.</summary>
    [JsonPropertyName("objectId")]
    public long ObjectId { get; init; }

    /// <summary>Conflict category (such as <c>attribute</c>, <c>geometry</c>, or <c>deleteUpdate</c>).</summary>
    [JsonPropertyName("conflictType")]
    public string ConflictType { get; init; } = string.Empty;

    /// <summary>Common-ancestor attribute image as JSON, or <c>null</c> when unavailable.</summary>
    [JsonPropertyName("baseAttributes")]
    public string? BaseAttributes { get; init; }

    /// <summary>DEFAULT branch attribute image as JSON, or <c>null</c> when deleted.</summary>
    [JsonPropertyName("defaultAttributes")]
    public string? DefaultAttributes { get; init; }

    /// <summary>Branch version attribute image as JSON, or <c>null</c> when deleted.</summary>
    [JsonPropertyName("versionAttributes")]
    public string? VersionAttributes { get; init; }

    /// <summary>Common-ancestor geometry as WKT, or <c>null</c> when unavailable.</summary>
    [JsonPropertyName("baseGeometry")]
    public string? BaseGeometry { get; init; }

    /// <summary>DEFAULT branch geometry as WKT, or <c>null</c> when deleted.</summary>
    [JsonPropertyName("defaultGeometry")]
    public string? DefaultGeometry { get; init; }

    /// <summary>Branch version geometry as WKT, or <c>null</c> when deleted.</summary>
    [JsonPropertyName("versionGeometry")]
    public string? VersionGeometry { get; init; }

    /// <summary>Per-field value differences across base, DEFAULT, and branch versions.</summary>
    [JsonPropertyName("fieldDiffs")]
    public IReadOnlyList<VersionConflictFieldDiffInfo> FieldDiffs { get; init; } = [];
}

/// <summary>Manual conflict resolution entry submitted to <c>resolveConflicts</c>.</summary>
public sealed record VersionConflictResolution
{
    /// <summary>Layer identifier containing the conflicting feature.</summary>
    public int LayerId { get; init; }

    /// <summary>Object identifier of the conflicting feature.</summary>
    public long ObjectId { get; init; }

    /// <summary>Resolution choice selecting version, DEFAULT, or base state.</summary>
    public VersionConflictResolutionChoice Choice { get; init; }
}

/// <summary>Response returned by synchronous <c>POST /versions/{versionGuid}/reconcile</c>.</summary>
public sealed class ReconcileVersionResponse
{
    /// <summary>Whether the reconcile request succeeded.</summary>
    [JsonPropertyName("success")]
    public bool Success { get; init; }

    /// <summary>Whether unresolved conflicts remain after reconcile.</summary>
    [JsonPropertyName("hasConflicts")]
    public bool HasConflicts { get; init; }

    /// <summary>Whether the version is eligible to post onto DEFAULT.</summary>
    [JsonPropertyName("canPost")]
    public bool CanPost { get; init; }

    /// <summary>Number of conflicts resolved automatically by the reconcile policy.</summary>
    [JsonPropertyName("autoResolvedCount")]
    public int AutoResolvedCount { get; init; }

    /// <summary>Whether changes were also posted during this reconcile call.</summary>
    [JsonPropertyName("posted")]
    public bool Posted { get; init; }

    /// <summary>Number of changes applied when posted.</summary>
    [JsonPropertyName("appliedChanges")]
    public int AppliedChanges { get; init; }

    /// <summary>Server generation recorded after posting.</summary>
    [JsonPropertyName("serverGeneration")]
    public long ServerGeneration { get; init; }

    /// <summary>Remaining conflicts requiring inspection or resolution.</summary>
    [JsonPropertyName("conflicts")]
    public IReadOnlyList<VersionConflictInfo> Conflicts { get; init; } = [];
}

/// <summary>Response returned by <c>GET /versions/{versionGuid}/inspectConflicts</c>.</summary>
public sealed class InspectConflictsResponse
{
    /// <summary>Whether the request succeeded.</summary>
    [JsonPropertyName("success")]
    public bool Success { get; init; }

    /// <summary>Whether pending conflicts exist on the branch version.</summary>
    [JsonPropertyName("hasConflicts")]
    public bool HasConflicts { get; init; }

    /// <summary>Pending conflicts awaiting resolution.</summary>
    [JsonPropertyName("conflicts")]
    public IReadOnlyList<VersionConflictInfo> Conflicts { get; init; } = [];
}

/// <summary>Response returned by <c>POST /versions/{versionGuid}/resolveConflicts</c>.</summary>
public sealed class ResolveConflictsResponse
{
    /// <summary>Whether the request succeeded.</summary>
    [JsonPropertyName("success")]
    public bool Success { get; init; }

    /// <summary>Number of conflicts resolved in this call.</summary>
    [JsonPropertyName("resolved")]
    public int Resolved { get; init; }

    /// <summary>Number of conflicts still unresolved.</summary>
    [JsonPropertyName("remaining")]
    public int Remaining { get; init; }

    /// <summary>Whether the version is now eligible to post onto DEFAULT.</summary>
    [JsonPropertyName("canPost")]
    public bool CanPost { get; init; }
}

/// <summary>Response returned by synchronous <c>POST /versions/{versionGuid}/post</c>.</summary>
public sealed class PostVersionResponse
{
    /// <summary>Whether changes were posted onto DEFAULT.</summary>
    [JsonPropertyName("success")]
    public bool Success { get; init; }

    /// <summary>Number of edits applied onto DEFAULT.</summary>
    [JsonPropertyName("appliedChanges")]
    public int AppliedChanges { get; init; }

    /// <summary>Server generation after posting.</summary>
    [JsonPropertyName("serverGeneration")]
    public long ServerGeneration { get; init; }

    /// <summary>Whether posting was blocked by unresolved conflicts.</summary>
    [JsonPropertyName("blockedByConflicts")]
    public bool BlockedByConflicts { get; init; }
}

/// <summary>Status snapshot for an asynchronous reconcile or post job.</summary>
public sealed class VersionJobResponse
{
    /// <summary>Whether the status request succeeded.</summary>
    [JsonPropertyName("success")]
    public bool Success { get; init; }

    /// <summary>Unique identifier of the asynchronous version job.</summary>
    [JsonPropertyName("jobId")]
    public string JobId { get; init; } = string.Empty;

    /// <summary>Operation kind (<c>reconcile</c> or <c>post</c>).</summary>
    [JsonPropertyName("kind")]
    public string Kind { get; init; } = string.Empty;

    /// <summary>Job state (<c>pending</c>, <c>running</c>, <c>succeeded</c>, <c>failed</c>, or <c>lockContended</c>).</summary>
    [JsonPropertyName("status")]
    public string Status { get; init; } = string.Empty;

    /// <summary>Server polling URL for this job.</summary>
    [JsonPropertyName("statusUrl")]
    [SuppressMessage("Design", "CA1056:URI-like properties should not be strings", Justification = "Mirrors JSON statusUrl string returned by VersionManagementServer.")]
    public string StatusUrl { get; init; } = string.Empty;

    /// <summary>Pending conflict count recorded by a reconcile job.</summary>
    [JsonPropertyName("conflictCount")]
    public int ConflictCount { get; init; }

    /// <summary>Automatically resolved conflict count recorded by a reconcile job.</summary>
    [JsonPropertyName("autoResolvedCount")]
    public int AutoResolvedCount { get; init; }

    /// <summary>Whether the version can post after this job.</summary>
    [JsonPropertyName("canPost")]
    public bool CanPost { get; init; }

    /// <summary>Number of applied changes recorded by a post job.</summary>
    [JsonPropertyName("appliedChanges")]
    public int AppliedChanges { get; init; }

    /// <summary>Server generation recorded by a post job.</summary>
    [JsonPropertyName("serverGeneration")]
    public long ServerGeneration { get; init; }

    /// <summary>Whether the post job was blocked by unresolved conflicts.</summary>
    [JsonPropertyName("blockedByConflicts")]
    public bool BlockedByConflicts { get; init; }

    /// <summary>Optional error message when the job failed.</summary>
    [JsonPropertyName("error")]
    public string? Error { get; init; }

    /// <summary>Whether the job has reached a terminal state.</summary>
    [JsonIgnore]
    public bool IsTerminal => Status is "succeeded" or "failed" or "lockContended";
}

internal sealed class VersionConflictResolutionWire
{
    [JsonPropertyName("layerId")]
    public int LayerId { get; init; }

    [JsonPropertyName("objectId")]
    public long ObjectId { get; init; }

    [JsonPropertyName("choice")]
    public required string Choice { get; init; }
}
