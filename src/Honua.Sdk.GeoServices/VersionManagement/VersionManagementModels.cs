// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Text.Json.Serialization;

namespace Honua.Sdk.GeoServices.VersionManagement;

/// <summary>Identifies a branch version within a GeoServices service.</summary>
public readonly record struct VersionTarget(string ServiceId, string VersionGuid);

/// <summary>Access level controlling who can view or manage a branch version.</summary>
public enum VersionAccessLevel
{
    /// <summary>Visible and manageable only by its owner and administrators.</summary>
    Private,

    /// <summary>Visible to readers; editable only by its owner and administrators.</summary>
    Protected,

    /// <summary>Visible to readers and open for collaboration.</summary>
    Public,
}

/// <summary>Service metadata returned by <c>VersionManagementServer</c>.</summary>
public sealed class VersionManagementServiceInfo
{
    /// <summary>Name of the default branch version.</summary>
    [JsonPropertyName("defaultVersionName")]
    public string DefaultVersionName { get; init; } = "sde.DEFAULT";

    /// <summary>Registry-formatted GUID of the default branch version.</summary>
    [JsonPropertyName("defaultVersionGuid")]
    public string DefaultVersionGuid { get; init; } = string.Empty;

    /// <summary>Capabilities advertised by the version management service.</summary>
    [JsonPropertyName("capabilities")]
    public VersionManagementCapabilities Capabilities { get; init; } = new();
}

/// <summary>Capabilities advertised by a <c>VersionManagementServer</c> endpoint.</summary>
public sealed class VersionManagementCapabilities
{
    /// <summary>Whether attribute-level conflict detection is supported.</summary>
    [JsonPropertyName("supportsConflictDetectionByAttribute")]
    public bool SupportsConflictDetectionByAttribute { get; init; }

    /// <summary>Whether partial post is supported.</summary>
    [JsonPropertyName("supportsPartialPost")]
    public bool SupportsPartialPost { get; init; }

    /// <summary>Whether difference queries from a moment are supported.</summary>
    [JsonPropertyName("supportsDifferencesFromMoment")]
    public bool SupportsDifferencesFromMoment { get; init; }

    /// <summary>Whether difference queries filtered by layers are supported.</summary>
    [JsonPropertyName("supportsDifferencesWithLayers")]
    public bool SupportsDifferencesWithLayers { get; init; }

    /// <summary>Whether asynchronous reconcile jobs are supported.</summary>
    [JsonPropertyName("supportsAsyncReconcile")]
    public bool SupportsAsyncReconcile { get; init; }

    /// <summary>Whether asynchronous post jobs are supported.</summary>
    [JsonPropertyName("supportsAsyncPost")]
    public bool SupportsAsyncPost { get; init; }

    /// <summary>Whether asynchronous difference queries are supported.</summary>
    [JsonPropertyName("supportsAsyncDifferences")]
    public bool SupportsAsyncDifferences { get; init; }

    /// <summary>Whether custom output spatial references are supported.</summary>
    [JsonPropertyName("supportsOutSR")]
    public bool SupportsOutSr { get; init; }

    /// <summary>Whether partial post operations are supported.</summary>
    [JsonPropertyName("supportsPartialPostOperation")]
    public bool SupportsPartialPostOperation { get; init; }

    /// <summary>Whether <c>versionInfos</c> supports name filtering.</summary>
    [JsonPropertyName("supportsVersionInfosNameFilter")]
    public bool SupportsVersionInfosNameFilter { get; init; }

    /// <summary>Whether multiple-reader single-writer locking is supported.</summary>
    [JsonPropertyName("supportsMultipleReadersSingleWriterLocking")]
    public bool SupportsMultipleReadersSingleWriterLocking { get; init; }

    /// <summary>Whether lock inspection metadata is supported.</summary>
    [JsonPropertyName("supportsLockInfos")]
    public bool SupportsLockInfos { get; init; }

    /// <summary>Whether creating a version from an explicit moment is supported.</summary>
    [JsonPropertyName("supportsCreateWithMoment")]
    public bool SupportsCreateWithMoment { get; init; }
}

/// <summary>Metadata describing a single branch version.</summary>
public sealed class VersionInfo
{
    /// <summary>Registry-formatted GUID of the version.</summary>
    [JsonPropertyName("versionGuid")]
    public string VersionGuid { get; init; } = string.Empty;

    /// <summary>Owner-qualified version name.</summary>
    [JsonPropertyName("versionName")]
    public string VersionName { get; init; } = string.Empty;

    /// <summary>Owner principal of the version.</summary>
    [JsonPropertyName("owner")]
    public string Owner { get; init; } = string.Empty;

    /// <summary>Access level wire value (<c>private</c>, <c>protected</c>, or <c>public</c>).</summary>
    [JsonPropertyName("access")]
    public string Access { get; init; } = string.Empty;

    /// <summary>Lifecycle status (<c>active</c>, <c>reconciling</c>, <c>posting</c>, or <c>deleted</c>).</summary>
    [JsonPropertyName("status")]
    public string Status { get; init; } = string.Empty;

    /// <summary>Optional description for the version.</summary>
    [JsonPropertyName("description")]
    public string? Description { get; init; }

    /// <summary>Optional parent version GUID.</summary>
    [JsonPropertyName("parentVersionGuid")]
    public string? ParentVersionGuid { get; init; }

    /// <summary>Creation moment in Unix milliseconds.</summary>
    [JsonPropertyName("creationMoment")]
    public long CreationMoment { get; init; }

    /// <summary>Last modified moment in Unix milliseconds.</summary>
    [JsonPropertyName("modifiedMoment")]
    public long ModifiedMoment { get; init; }
}

/// <summary>Response returned by <c>GET /versions</c>.</summary>
public sealed class VersionListResponse
{
    /// <summary>Branch versions visible to the caller.</summary>
    [JsonPropertyName("versions")]
    public IReadOnlyList<VersionInfo> Versions { get; init; } = [];
}

/// <summary>Summary entry returned by <c>GET /versionInfos</c>.</summary>
public sealed class VersionInfosEntry
{
    /// <summary>Owner-qualified version name.</summary>
    [JsonPropertyName("versionName")]
    public string VersionName { get; init; } = string.Empty;

    /// <summary>Registry-formatted GUID of the version.</summary>
    [JsonPropertyName("versionGuid")]
    public string VersionGuid { get; init; } = string.Empty;

    /// <summary>Optional description for the version.</summary>
    [JsonPropertyName("description")]
    public string? Description { get; init; }

    /// <summary>Creation timestamp in Unix milliseconds.</summary>
    [JsonPropertyName("creationDate")]
    public long CreationDate { get; init; }

    /// <summary>Last modified timestamp in Unix milliseconds.</summary>
    [JsonPropertyName("modifiedDate")]
    public long ModifiedDate { get; init; }

    /// <summary>Access level wire value (<c>private</c>, <c>protected</c>, or <c>public</c>).</summary>
    [JsonPropertyName("access")]
    public string Access { get; init; } = string.Empty;
}

/// <summary>Response returned by <c>GET /versionInfos</c>.</summary>
public sealed class VersionInfosResponse
{
    /// <summary>DEFAULT and branch version summaries visible to the caller.</summary>
    [JsonPropertyName("versions")]
    public IReadOnlyList<VersionInfosEntry> Versions { get; init; } = [];

    /// <summary>Whether the operation succeeded.</summary>
    [JsonPropertyName("success")]
    public bool Success { get; init; }
}

/// <summary>Request payload for creating a new branch version.</summary>
public sealed record CreateVersionRequest
{
    /// <summary>Name of the new branch version.</summary>
    public required string VersionName { get; init; }

    /// <summary>Optional access permission for the new branch version.</summary>
    public VersionAccessLevel? AccessPermission { get; init; }

    /// <summary>Optional human-readable description.</summary>
    public string? Description { get; init; }
}

/// <summary>Response returned by <c>POST /create</c>.</summary>
public sealed class CreateVersionResponse
{
    /// <summary>Whether the version creation succeeded.</summary>
    [JsonPropertyName("success")]
    public bool Success { get; init; }

    /// <summary>Metadata of the newly created branch version.</summary>
    [JsonPropertyName("versionInfo")]
    public VersionInfo VersionInfo { get; init; } = new();
}

/// <summary>Request payload for altering a branch version's metadata.</summary>
public sealed record AlterVersionRequest
{
    /// <summary>Optional new branch version name.</summary>
    public string? VersionName { get; init; }

    /// <summary>Optional updated access permission.</summary>
    public VersionAccessLevel? AccessPermission { get; init; }

    /// <summary>Optional updated description.</summary>
    public string? Description { get; init; }
}

/// <summary>Response carrying a branch generation or timestamp moment.</summary>
public sealed class VersionMomentResponse
{
    /// <summary>Whether the operation succeeded.</summary>
    [JsonPropertyName("success")]
    public bool Success { get; init; }

    /// <summary>Durable branch generation or timestamp moment returned by the server.</summary>
    [JsonPropertyName("moment")]
    public long Moment { get; init; }
}
