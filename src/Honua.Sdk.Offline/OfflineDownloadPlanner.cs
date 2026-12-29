// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Abstractions.Features;
using Honua.Sdk.Offline.Abstractions;

namespace Honua.Sdk.Offline;

/// <summary>
/// Planned query for one offline source.
/// </summary>
public sealed record OfflineDownloadRequest
{
    /// <summary>Offline package identifier.</summary>
    public required string PackageId { get; init; }

    /// <summary>Source identifier inside the package.</summary>
    public required string SourceId { get; init; }

    /// <summary>Source descriptor used to create the provider query.</summary>
    public required SourceDescriptor Source { get; init; }

    /// <summary>Provider-neutral query request.</summary>
    public required FeatureQueryRequest Query { get; init; }

    /// <summary>Maximum number of features to store for this source.</summary>
    public int? MaxFeatureCount { get; init; }
}

/// <summary>
/// Download plan for an offline package.
/// </summary>
public sealed record OfflineDownloadPlan
{
    /// <summary>Offline package identifier.</summary>
    public required string PackageId { get; init; }

    /// <summary>Planned source downloads.</summary>
    public IReadOnlyList<OfflineDownloadRequest> Requests { get; init; } = [];
}

/// <summary>
/// Builds bounded provider-neutral feature queries from offline package manifests.
/// </summary>
public static class OfflineDownloadPlanner
{
    /// <summary>
    /// Creates a download plan for every source in an offline package manifest.
    /// </summary>
    public static OfflineDownloadPlan CreatePlan(OfflinePackageManifest manifest)
    {
        ArgumentNullException.ThrowIfNull(manifest);
        ArgumentException.ThrowIfNullOrWhiteSpace(manifest.PackageId);

        return new OfflineDownloadPlan
        {
            PackageId = manifest.PackageId,
            Requests = manifest.Sources.Select(source => CreateRequest(manifest, source)).ToArray(),
        };
    }

    /// <summary>
    /// Creates a download request for one source in an offline package manifest.
    /// </summary>
    public static OfflineDownloadRequest CreateRequest(
        OfflinePackageManifest manifest,
        OfflineSourceDescriptor source)
    {
        ArgumentNullException.ThrowIfNull(manifest);
        ArgumentNullException.ThrowIfNull(source);
        ArgumentException.ThrowIfNullOrWhiteSpace(manifest.PackageId);
        ArgumentException.ThrowIfNullOrWhiteSpace(source.SourceId);
        if (source.MaxFeatureCount is <= 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(source), source.MaxFeatureCount, "The maximum feature count of an offline source must be positive.");
        }

        return new OfflineDownloadRequest
        {
            PackageId = manifest.PackageId,
            SourceId = source.SourceId,
            Source = source.Source,
            Query = source.ToQueryRequest(),
            MaxFeatureCount = source.MaxFeatureCount,
        };
    }
}
