// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Globalization;
using Honua.Sdk.Abstractions;
using Honua.Sdk.Abstractions.Features;
using Honua.Sdk.Offline.Abstractions;
using Polly;

namespace Honua.Sdk.Offline;

public sealed partial class OfflineSyncEngine
{
    // GeoServices REST per-feature edit result codes.
    private const int UpdateConflictCode = 1004;
    private const int FeatureLockedCode = 1005;
    private const int CommitOutcomeUnknownCode = 1009;

    private const int HttpLocked = 423;
    private const string GrpcFailedPrecondition = "9";
    private const string GrpcOutOfRange = "11";
    private const string GrpcUnimplemented = "12";

    private async Task<UploadApplicationResult> HandleConflictAsync(
        OfflineChangeJournalEntry operation,
        UploadEvaluation upload,
        CancellationToken cancellationToken)
    {
        if (_options.ConflictStrategy == OfflineConflictStrategy.ServerWins)
        {
            await _changeJournal.MarkSucceededAsync(operation.OperationId, cancellationToken).ConfigureAwait(false);
            return UploadApplicationResult.Success;
        }

        if (_options.ConflictStrategy == OfflineConflictStrategy.ClientWins)
        {
            var forced = await UploadOperationAsync(operation, EditWriteMode.Forced, cancellationToken).ConfigureAwait(false);
            if (forced.Outcome != UploadEvaluationOutcome.Conflict)
            {
                return await ApplyUploadOutcomeAsync(operation, forced, cancellationToken).ConfigureAwait(false);
            }
        }

        return await RecordConflictAsync(operation, upload).ConfigureAwait(false);
    }

    private async Task<UploadApplicationResult> RecordConflictAsync(
        OfflineChangeJournalEntry operation,
        UploadEvaluation upload)
    {
        var reason = upload.Reason ?? "conflict requires review";
        LogPushOperationConflict(_logger, operation.PackageId, operation.SourceId, operation.OperationId, reason);
        var conflict = new OfflineConflictEnvelope
        {
            OperationId = operation.OperationId,
            PackageId = operation.PackageId,
            SourceId = operation.SourceId,
            LocalOperation = operation,
            ServerFeature = upload.ServerFeature,
            Error = upload.Error,
            Reason = reason,
        };

        // A canceled add can be stored on the server, so the journal must hold it even though the run ends.
        await _changeJournal.MarkConflictAsync(conflict, CancellationToken.None).ConfigureAwait(false);
        return UploadApplicationResult.Conflict(ToFatalFailure(operation, reason), conflict);
    }

    private static FeatureEditError? FindFirstError(FeatureEditResponse response)
        => response.Error ??
           response.AddResults.FirstOrDefault(result => result.Error is not null)?.Error ??
           response.UpdateResults.FirstOrDefault(result => result.Error is not null)?.Error ??
           response.DeleteResults.FirstOrDefault(result => result.Error is not null)?.Error;

    private static bool IsConflict(FeatureEditError? error)
        => error?.Code is 409 or 412 or UpdateConflictCode;

    private static bool IsRetryable(FeatureEditError? error)
        => error is { NotSent: true }
            || error?.Code is 408 or HttpLocked or 429 or 500 or 502 or 503 or 504 or FeatureLockedCode;

    private static bool IsCommitUnknown(FeatureEditError? error)
        => error is { CommitUnknown: true } or { Code: CommitOutcomeUnknownCode };

    private static bool IsConflict(HonuaException exception)
        => exception.HttpStatus is 409 or 412
            || exception.FailureKind == HonuaFailureKind.Conflict
            || GetEditErrorCode(exception) == UpdateConflictCode;

    // An answer that could not be read, a failure without a code, or a refusal after a lost reply does not say whether
    // the edit was applied.
    private static bool IsCommitUnknown(HonuaException exception)
        => GetEditErrorCode(exception) is { } code
            ? code == CommitOutcomeUnknownCode
            : exception.HttpStatus is >= 200 and < 300
                || (exception.WriteMayHaveCommitted
                    && (exception.FailureKind is HonuaFailureKind.InvalidResponse or HonuaFailureKind.Conflict || !IsRetryable(exception)));

    private static int? GetEditErrorCode(HonuaException exception)
        => exception is { HttpStatus: >= 200 and < 300, FailureReceipt.ProtocolCode: { } protocolCode }
            && int.TryParse(protocolCode, CultureInfo.InvariantCulture, out var code) ? code : null;

    // An SDK exception classifies its own failure. Any other exception is as transient as its cause.
    private static bool IsRetryableSyncException(Exception? exception)
        => exception switch
        {
            null => false,
            HonuaException failure => IsRetryable(failure),
            HttpRequestException or IOException or TimeoutException or OperationCanceledException or ExecutionRejectedException => true,
            _ => IsRetryableSyncException(exception.InnerException),
        };

    // An unclassified failure or an expired sign-in says nothing about the edit, so it stays queued.
    private static bool IsRetryable(HonuaException failure)
        => failure.Retryable
            || failure.FailureKind is HonuaFailureKind.Authentication or HonuaFailureKind.Transport
                or HonuaFailureKind.Timeout or HonuaFailureKind.Server or HonuaFailureKind.Unavailable
            || failure is { FailureKind: HonuaFailureKind.InvalidResponse, MachineCode: not "response_too_large" }
            || (failure.FailureKind == HonuaFailureKind.Unknown && !IsRejection(failure));

    private static bool IsRejection(HonuaException exception)
        => exception.HttpStatus switch
        {
            null => exception.FailureReceipt?.ProtocolCode is GrpcFailedPrecondition or GrpcOutOfRange or GrpcUnimplemented,
            >= 200 and < 300 => GetEditErrorCode(exception) is not (null or FeatureLockedCode or HttpLocked),
            >= 400 and < 500 and not HttpLocked => true,
            _ => false,
        };

    private static string FormatException(Exception exception)
        => exception.ToString();

    private static OfflineSyncFailure ToRetryableFailure(OfflineChangeJournalEntry operation, string reason)
        => new()
        {
            OperationId = operation.OperationId,
            PackageId = operation.PackageId,
            SourceId = operation.SourceId,
            Retryable = true,
            Reason = reason,
        };

    private static OfflineSyncFailure ToFatalFailure(OfflineChangeJournalEntry operation, string reason)
        => new()
        {
            OperationId = operation.OperationId,
            PackageId = operation.PackageId,
            SourceId = operation.SourceId,
            Retryable = false,
            Reason = reason,
        };

    private enum EditWriteMode
    {
        Normal,
        Forced,
    }

    private sealed record EditRequestBuildResult
    {
        public EditRequestBuildResult(FeatureEditRequest request)
        {
            Request = request;
        }

        public EditRequestBuildResult(string failureReason)
        {
            FailureReason = failureReason;
            Request = new FeatureEditRequest();
        }

        public FeatureEditRequest Request { get; }

        public string? FailureReason { get; }
    }

    private sealed record UploadEvaluation(
        UploadEvaluationOutcome Outcome, string? Reason, FeatureEditError? Error)
    {
        public FeatureEditResponse? Response { get; init; }

        public FeatureRecord? ServerFeature { get; init; }

        public static UploadEvaluation Success(FeatureEditResponse response) =>
            new(UploadEvaluationOutcome.Success, null, null) { Response = response };

        public static UploadEvaluation Conflict(string reason, FeatureEditError? error) =>
            new(UploadEvaluationOutcome.Conflict, reason, error);

        public static UploadEvaluation RequiresReview(string reason, FeatureEditError? error) =>
            new(UploadEvaluationOutcome.RequiresReview, reason, error);

        public static UploadEvaluation Retryable(string reason, FeatureEditError? error) =>
            new(UploadEvaluationOutcome.RetryableFailure, reason, error);

        public static UploadEvaluation Fatal(string reason, FeatureEditError? error = null) =>
            new(UploadEvaluationOutcome.FatalFailure, reason, error);
    }

    private enum UploadEvaluationOutcome
    {
        Success,
        Conflict,
        RequiresReview,
        RetryableFailure,
        FatalFailure,
    }
}
