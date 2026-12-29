// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Offline.Abstractions;
using Microsoft.Extensions.Logging;

namespace Honua.Sdk.Offline;

public sealed partial class OfflineSyncEngine
{
    [LoggerMessage(EventId = 1000, Level = LogLevel.Information, Message = "Starting offline sync for package {PackageId}.")]
    private static partial void LogSyncStarted(ILogger logger, string packageId);

    [LoggerMessage(EventId = 1001, Level = LogLevel.Information, Message = "Offline sync package {PackageId} entered {Phase} phase.")]
    private static partial void LogPackagePhase(ILogger logger, string packageId, OfflineSyncPhase phase);

    [LoggerMessage(
        EventId = 1002,
        Level = LogLevel.Information,
        Message = "Offline sync package {PackageId} source {SourceId} entered {Phase} phase.")]
    private static partial void LogSourcePhase(ILogger logger, string packageId, string sourceId, OfflineSyncPhase phase);

    [LoggerMessage(
        EventId = 1003,
        Level = LogLevel.Information,
        Message = "Offline sync completed for package {PackageId}; pushed {SucceededOperations} operations and stored {StoredFeatureCount} features.")]
    private static partial void LogSyncCompleted(
        ILogger logger,
        string packageId,
        int succeededOperations,
        int storedFeatureCount);

    [LoggerMessage(
        EventId = 1004,
        Level = LogLevel.Warning,
        Message = "Offline sync completed with failures for package {PackageId}; push failures: {PushFailureCount}; pull failures: {PullFailureCount}; unsent edits: {PendingChangeCount}; failed edits: {FailedChangeCount}.")]
    private static partial void LogSyncCompletedWithFailures(
        ILogger logger,
        string packageId,
        int pushFailureCount,
        int pullFailureCount,
        int pendingChangeCount,
        int failedChangeCount);

    [LoggerMessage(
        EventId = 1005,
        Level = LogLevel.Information,
        Message = "Offline sync canceled for package {PackageId} during {Phase} phase.")]
    private static partial void LogSyncCanceled(ILogger logger, string packageId, OfflineSyncPhase phase);

    [LoggerMessage(
        EventId = 1006,
        Level = LogLevel.Error,
        Message = "Offline sync failed for package {PackageId} during {Phase} phase.")]
    private static partial void LogSyncFailed(ILogger logger, Exception exception, string packageId, OfflineSyncPhase phase);

    [LoggerMessage(
        EventId = 1010,
        Level = LogLevel.Information,
        Message = "Starting offline pull for package {PackageId} across {SourceCount} sources.")]
    private static partial void LogPullStarted(ILogger logger, string packageId, int sourceCount);

    [LoggerMessage(
        EventId = 1011,
        Level = LogLevel.Information,
        Message = "Offline pull stored {StoredFeatureCount} features for package {PackageId} source {SourceId}.")]
    private static partial void LogPullSourceCompleted(
        ILogger logger,
        string packageId,
        string sourceId,
        int storedFeatureCount);

    [LoggerMessage(
        EventId = 1012,
        Level = LogLevel.Warning,
        Message = "Offline pull source failed with a retryable exception for package {PackageId} source {SourceId}.")]
    private static partial void LogPullSourceRetryableFailure(
        ILogger logger,
        Exception exception,
        string packageId,
        string sourceId);

    [LoggerMessage(
        EventId = 1013,
        Level = LogLevel.Error,
        Message = "Offline pull source failed with a non-retryable exception for package {PackageId} source {SourceId}.")]
    private static partial void LogPullSourceFatalFailure(
        ILogger logger,
        Exception exception,
        string packageId,
        string sourceId);

    [LoggerMessage(
        EventId = 1020,
        Level = LogLevel.Information,
        Message = "Starting offline push for package {PackageId}.")]
    private static partial void LogPushStarted(ILogger logger, string packageId);

    [LoggerMessage(
        EventId = 1021,
        Level = LogLevel.Warning,
        Message = "Offline push canceled for package {PackageId} while operation {OperationId} was active.")]
    private static partial void LogPushCanceled(ILogger logger, string packageId, string operationId);

    [LoggerMessage(
        EventId = 1022,
        Level = LogLevel.Error,
        Message = "Offline push operation {OperationId} for package {PackageId} source {SourceId} exceeded max attempts: {AttemptCount}/{MaxAttempts}.")]
    private static partial void LogPushOperationMaxAttempts(
        ILogger logger,
        string packageId,
        string sourceId,
        string operationId,
        int attemptCount,
        int maxAttempts);

    [LoggerMessage(
        EventId = 1023,
        Level = LogLevel.Debug,
        Message = "Offline push operation {OperationId} succeeded for package {PackageId} source {SourceId}.")]
    private static partial void LogPushOperationSucceeded(ILogger logger, string packageId, string sourceId, string operationId);

    [LoggerMessage(
        EventId = 1024,
        Level = LogLevel.Warning,
        Message = "Offline push operation {OperationId} for package {PackageId} source {SourceId} failed with a retryable exception.")]
    private static partial void LogPushOperationRetryableException(
        ILogger logger,
        Exception exception,
        string packageId,
        string sourceId,
        string operationId);

    [LoggerMessage(
        EventId = 1025,
        Level = LogLevel.Warning,
        Message = "Offline push operation {OperationId} for package {PackageId} source {SourceId} reported retryable provider failure: {Reason}.")]
    private static partial void LogPushOperationRetryableProviderFailure(
        ILogger logger,
        string packageId,
        string sourceId,
        string operationId,
        string reason);

    [LoggerMessage(
        EventId = 1026,
        Level = LogLevel.Error,
        Message = "Offline push operation {OperationId} for package {PackageId} source {SourceId} reported fatal provider failure: {Reason}.")]
    private static partial void LogPushOperationFatalProviderFailure(
        ILogger logger,
        string packageId,
        string sourceId,
        string operationId,
        string reason);

    [LoggerMessage(
        EventId = 1027,
        Level = LogLevel.Warning,
        Message = "Offline push operation {OperationId} for package {PackageId} source {SourceId} reported a conflict: {Reason}.")]
    private static partial void LogPushOperationConflict(
        ILogger logger,
        string packageId,
        string sourceId,
        string operationId,
        string reason);

    [LoggerMessage(
        EventId = 1028,
        Level = LogLevel.Warning,
        Message = "Offline push operation {OperationId} for package {PackageId} source {SourceId} has no base feature and is sent without a check for server changes.")]
    private static partial void LogPushOperationUnchecked(
        ILogger logger,
        string packageId,
        string sourceId,
        string operationId);

    [LoggerMessage(
        EventId = 1029,
        Level = LogLevel.Error,
        Message = "Offline push could not release operation {OperationId} of package {PackageId}; the journal still holds it as claimed.")]
    private static partial void LogPushClaimNotReleased(ILogger logger, Exception exception, string packageId, string operationId);

    [LoggerMessage(
        EventId = 1030,
        Level = LogLevel.Warning,
        Message = "Offline push could not read whether the feature of operation {OperationId} for package {PackageId} source {SourceId} still exists.")]
    private static partial void LogPushFeatureNotRead(
        ILogger logger,
        Exception exception,
        string packageId,
        string sourceId,
        string operationId);
}
