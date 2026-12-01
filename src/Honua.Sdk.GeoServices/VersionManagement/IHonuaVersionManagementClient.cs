// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

namespace Honua.Sdk.GeoServices.VersionManagement;

/// <summary>Client interface for the Honua GeoServices <c>VersionManagementServer</c> branch-versioning API.</summary>
public interface IHonuaVersionManagementClient
{
    /// <summary>Gets service-level metadata and capabilities for <c>VersionManagementServer</c>.</summary>
    Task<VersionManagementServiceInfo> GetServiceInfoAsync(string serviceId, CancellationToken cancellationToken = default);

    /// <summary>Lists branch versions visible to the caller.</summary>
    Task<VersionListResponse> ListVersionsAsync(string serviceId, CancellationToken cancellationToken = default);

    /// <summary>Lists DEFAULT and branch version summaries, optionally filtered by owner.</summary>
    Task<VersionInfosResponse> GetVersionInfosAsync(string serviceId, string? ownerFilter = null, CancellationToken cancellationToken = default);

    /// <summary>Gets metadata for a single branch version by GUID.</summary>
    Task<VersionInfo> GetVersionAsync(string serviceId, string versionGuid, CancellationToken cancellationToken = default);

    /// <summary>Creates a new branch version.</summary>
    Task<CreateVersionResponse> CreateVersionAsync(string serviceId, CreateVersionRequest request, CancellationToken cancellationToken = default);

    /// <summary>Deletes a branch version by GUID.</summary>
    Task<VersionMomentResponse> DeleteVersionAsync(string serviceId, string versionGuid, CancellationToken cancellationToken = default);

    /// <summary>Deletes a branch version by owner-qualified or bare name.</summary>
    Task<VersionMomentResponse> DeleteVersionByNameAsync(string serviceId, string versionName, CancellationToken cancellationToken = default);

    /// <summary>Alters a branch version's name, access level, or description.</summary>
    Task<VersionMomentResponse> AlterVersionAsync(string serviceId, string versionGuid, AlterVersionRequest request, CancellationToken cancellationToken = default);

    /// <summary>Begins a read session on a branch version and returns its branch moment.</summary>
    Task<VersionMomentResponse> StartReadingAsync(string serviceId, string versionGuid, CancellationToken cancellationToken = default);

    /// <summary>Ends a read session on a branch version.</summary>
    Task<VersionMomentResponse> StopReadingAsync(string serviceId, string versionGuid, CancellationToken cancellationToken = default);

    /// <summary>Begins an edit session on a branch version and returns its branch moment.</summary>
    Task<VersionMomentResponse> StartEditingAsync(string serviceId, string versionGuid, CancellationToken cancellationToken = default);

    /// <summary>Ends an edit session on a branch version.</summary>
    Task<VersionMomentResponse> StopEditingAsync(string serviceId, string versionGuid, CancellationToken cancellationToken = default);

    /// <summary>Synchronously reconciles a branch version against DEFAULT.</summary>
    Task<ReconcileVersionResponse> ReconcileAsync(string serviceId, string versionGuid, ReconcileVersionRequest? request = null, CancellationToken cancellationToken = default);

    /// <summary>Starts an asynchronous reconcile job against DEFAULT and returns the job handle.</summary>
    Task<VersionJobResponse> StartReconcileJobAsync(string serviceId, string versionGuid, ReconcileVersionRequest? request = null, CancellationToken cancellationToken = default);

    /// <summary>Inspects pending conflicts on a branch version.</summary>
    Task<InspectConflictsResponse> InspectConflictsAsync(string serviceId, string versionGuid, CancellationToken cancellationToken = default);

    /// <summary>Submits manual conflict resolutions for a branch version.</summary>
    Task<ResolveConflictsResponse> ResolveConflictsAsync(string serviceId, string versionGuid, IReadOnlyList<VersionConflictResolution> resolutions, CancellationToken cancellationToken = default);

    /// <summary>Synchronously posts a reconciled branch version's edits onto DEFAULT.</summary>
    Task<PostVersionResponse> PostAsync(string serviceId, string versionGuid, CancellationToken cancellationToken = default);

    /// <summary>Starts an asynchronous post job onto DEFAULT and returns the job handle.</summary>
    Task<VersionJobResponse> StartPostJobAsync(string serviceId, string versionGuid, CancellationToken cancellationToken = default);

    /// <summary>Polls the status of an asynchronous reconcile or post job.</summary>
    Task<VersionJobResponse> GetJobStatusAsync(string serviceId, string versionGuid, string jobId, CancellationToken cancellationToken = default);

    /// <summary>Opens an <see cref="IAsyncDisposable"/> read session that automatically calls <see cref="StopReadingAsync"/> on disposal.</summary>
    Task<VersionReadSession> BeginReadSessionAsync(string serviceId, string versionGuid, CancellationToken cancellationToken = default);

    /// <summary>Opens an <see cref="IAsyncDisposable"/> edit session that automatically calls <see cref="StopEditingAsync"/> on disposal.</summary>
    Task<VersionEditSession> BeginEditSessionAsync(string serviceId, string versionGuid, CancellationToken cancellationToken = default);
}
