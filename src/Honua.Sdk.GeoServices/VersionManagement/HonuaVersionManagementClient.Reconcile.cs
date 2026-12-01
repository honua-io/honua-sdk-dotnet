// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Text.Json;

namespace Honua.Sdk.GeoServices.VersionManagement;

public sealed partial class HonuaVersionManagementClient
{
    /// <summary>Synchronously reconciles a branch version against DEFAULT.</summary>
    public Task<ReconcileVersionResponse> ReconcileAsync(
        VersionTarget target,
        ReconcileVersionRequest? request = null,
        CancellationToken cancellationToken = default)
    {
        var parameters = BuildReconcileParameters(request);
        if (request is { WithPost: true })
        {
            parameters.Add(("withPost", "true"));
        }

        return PostFormJsonAsync(
            new JsonRequest<ReconcileVersionResponse>(
                $"{BuildVersionPath(target.ServiceId, target.VersionGuid)}/reconcile",
                VersionManagementJsonContext.Default.ReconcileVersionResponse,
                "reconcile"),
            parameters,
            cancellationToken);
    }

    /// <summary>Starts an asynchronous reconcile job against DEFAULT and returns the job handle.</summary>
    public Task<VersionJobResponse> StartReconcileJobAsync(
        VersionTarget target,
        ReconcileVersionRequest? request = null,
        CancellationToken cancellationToken = default)
    {
        if (request is { WithPost: true })
        {
            throw new ArgumentException(
                "WithPost is only supported for synchronous ReconcileAsync; call StartPostJobAsync after the reconcile job succeeds.",
                nameof(request));
        }

        var parameters = BuildReconcileParameters(request);
        parameters.Add(("async", "true"));

        return PostFormJsonAsync(
            new JsonRequest<VersionJobResponse>(
                $"{BuildVersionPath(target.ServiceId, target.VersionGuid)}/reconcile",
                VersionManagementJsonContext.Default.VersionJobResponse,
                "reconcile job"),
            parameters,
            cancellationToken);
    }

    /// <summary>Inspects pending conflicts on a branch version.</summary>
    public Task<InspectConflictsResponse> InspectConflictsAsync(
        string serviceId,
        string versionGuid,
        CancellationToken cancellationToken = default)
        => GetJsonAsync(
            new JsonRequest<InspectConflictsResponse>(
                $"{BuildVersionPath(serviceId, versionGuid)}/inspectConflicts?f=json",
                VersionManagementJsonContext.Default.InspectConflictsResponse,
                "inspect conflicts"),
            cancellationToken);

    /// <summary>Submits manual conflict resolutions for a branch version.</summary>
    public Task<ResolveConflictsResponse> ResolveConflictsAsync(
        VersionTarget target,
        IReadOnlyList<VersionConflictResolution> resolutions,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(resolutions);
        if (resolutions.Count == 0)
        {
            throw new ArgumentException("At least one conflict resolution is required.", nameof(resolutions));
        }

        var wire = new VersionConflictResolutionWire[resolutions.Count];
        for (var i = 0; i < resolutions.Count; i++)
        {
            var item = resolutions[i] ?? throw new ArgumentException("Conflict resolution entries must not be null.", nameof(resolutions));
            wire[i] = new VersionConflictResolutionWire
            {
                LayerId = item.LayerId,
                ObjectId = item.ObjectId,
                Choice = ChoiceToWire(item.Choice),
            };
        }

        var json = JsonSerializer.Serialize(wire, VersionManagementJsonContext.Default.VersionConflictResolutionWireArray);
        var parameters = new (string Key, string? Value)[]
        {
            ("f", "json"),
            ("conflicts", json),
        };

        return PostFormJsonAsync(
            new JsonRequest<ResolveConflictsResponse>(
                $"{BuildVersionPath(target.ServiceId, target.VersionGuid)}/resolveConflicts",
                VersionManagementJsonContext.Default.ResolveConflictsResponse,
                "resolve conflicts"),
            parameters,
            cancellationToken);
    }

    /// <summary>Synchronously posts a reconciled branch version's edits onto DEFAULT.</summary>
    public Task<PostVersionResponse> PostAsync(
        string serviceId,
        string versionGuid,
        CancellationToken cancellationToken = default)
        => PostFormJsonAsync(
            new JsonRequest<PostVersionResponse>(
                $"{BuildVersionPath(serviceId, versionGuid)}/post",
                VersionManagementJsonContext.Default.PostVersionResponse,
                "post version"),
            [("f", "json")],
            cancellationToken);

    /// <summary>Starts an asynchronous post job onto DEFAULT and returns the job handle.</summary>
    public Task<VersionJobResponse> StartPostJobAsync(
        string serviceId,
        string versionGuid,
        CancellationToken cancellationToken = default)
        => PostFormJsonAsync(
            new JsonRequest<VersionJobResponse>(
                $"{BuildVersionPath(serviceId, versionGuid)}/post",
                VersionManagementJsonContext.Default.VersionJobResponse,
                "post job"),
            [("f", "json"), ("async", "true")],
            cancellationToken);

    /// <summary>Polls the status of an asynchronous reconcile or post job.</summary>
    public Task<VersionJobResponse> GetJobStatusAsync(
        VersionTarget target,
        string jobId,
        CancellationToken cancellationToken = default)
    {
        var escapedJobId = NormalizeGuidSegment(jobId, nameof(jobId));
        return GetJsonAsync(
            new JsonRequest<VersionJobResponse>(
                $"{BuildVersionPath(target.ServiceId, target.VersionGuid)}/jobs/{escapedJobId}?f=json",
                VersionManagementJsonContext.Default.VersionJobResponse,
                "version job status"),
            cancellationToken);
    }

    private static List<(string Key, string? Value)> BuildReconcileParameters(ReconcileVersionRequest? request)
    {
        var parameters = new List<(string Key, string? Value)>(5) { ("f", "json") };
        if (request is null)
        {
            return parameters;
        }

        if (request.ConflictResolution is { } policy)
        {
            parameters.Add(("conflictResolution", PolicyToWire(policy)));
        }

        if (request.ConflictDetection is { } detection)
        {
            parameters.Add(("conflictDetection", DetectionToWire(detection)));
        }

        if (request.AbortIfConflicts)
        {
            parameters.Add(("abortIfConflicts", "true"));
        }

        return parameters;
    }

    private static string PolicyToWire(VersionReconcilePolicy policy) => policy switch
    {
        VersionReconcilePolicy.None => "none",
        VersionReconcilePolicy.LastWriteWins => "lastWriteWins",
        VersionReconcilePolicy.VersionWins => "versionWins",
        VersionReconcilePolicy.DefaultWins => "defaultWins",
        _ => throw new ArgumentOutOfRangeException(nameof(policy), policy, "Unsupported reconcile policy."),
    };

    private static string DetectionToWire(VersionConflictDetection detection) => detection switch
    {
        VersionConflictDetection.ByAttribute => "byAttribute",
        VersionConflictDetection.ByObject => "byObject",
        _ => throw new ArgumentOutOfRangeException(nameof(detection), detection, "Unsupported conflict detection mode."),
    };

    private static string ChoiceToWire(VersionConflictResolutionChoice choice) => choice switch
    {
        VersionConflictResolutionChoice.TakeVersion => "version",
        VersionConflictResolutionChoice.TakeDefault => "default",
        VersionConflictResolutionChoice.TakeBase => "base",
        _ => throw new ArgumentOutOfRangeException(nameof(choice), choice, "Unsupported conflict resolution choice."),
    };
}
