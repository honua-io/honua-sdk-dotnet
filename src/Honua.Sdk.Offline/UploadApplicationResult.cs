// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Abstractions.Features;
using Honua.Sdk.Offline.Abstractions;

namespace Honua.Sdk.Offline;

internal sealed record UploadApplicationResult(
    int Succeeded,
    int Conflicts,
    int RetryableFailures,
    int FatalFailures,
    IReadOnlyList<OfflineSyncFailure> Failures)
{
    public static readonly UploadApplicationResult Success = new(1, 0, 0, 0, []);

    public OfflineConflictEnvelope? RecordedConflict { get; init; }

    public FeatureEditResult? AddedFeature { get; init; }

    public bool SuggestsOutage { get; init; }

    public bool LeavesJournal => Conflicts == 0 && RetryableFailures == 0;

    public static UploadApplicationResult Conflict(OfflineSyncFailure failure, OfflineConflictEnvelope conflict) =>
        new(0, 1, 0, 0, [failure]) { RecordedConflict = conflict };

    public static UploadApplicationResult RetryableFailure(OfflineSyncFailure failure) =>
        new(0, 0, 1, 0, [failure]);

    public static UploadApplicationResult FatalFailure(OfflineSyncFailure failure) =>
        new(0, 0, 0, 1, [failure]);
}
