// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Abstractions;
using Honua.Sdk.Abstractions.Features;
using Honua.Sdk.Offline.Abstractions;
using Polly;

namespace Honua.Sdk.Offline;

public sealed partial class OfflineSyncEngine
{
    // GeoServices REST per-feature edit result codes (includes Honua's updated codes alongside legacy codes during transition).
    private const int UnspecifiedErrorCode = 1000;
    private const int UpdateNotFoundCode = 1002;
    private const int ObjectMissingCode = 1011;
    private const int UpdateConflictCode = 1004;
    private const int HonuaUpdateConflictCode = 3002;
    private const int FeatureLockedCode = 1005;
    private const int HonuaFeatureLockedCode = 3003;
    private const int NotPermittedCode = 1007;
    private const int CommitOutcomeUnknownCode = 1009;
    private const int HonuaCommitOutcomeUnknownCode = 3005;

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
            var forced = await UploadOperationAsync(operation with { Delivery = upload.Delivery ?? operation.Delivery }, EditWriteMode.Forced, cancellationToken).ConfigureAwait(false);
            forced = await SettleMissingFeatureAsync(operation, forced, cancellationToken).ConfigureAwait(false);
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
        => error?.Code is 409 or 412 or UpdateConflictCode or HonuaUpdateConflictCode;

    private static bool IsNotFound(FeatureEditError? error) => error?.Code is 404 or UpdateNotFoundCode or ObjectMissingCode;

    private static bool IsRetryable(FeatureEditError? error)
        => error is { NotSent: true }
            || error?.Code is { } code && (EditDelivery.IsOutage(code) || code is EditDelivery.HttpLocked or FeatureLockedCode or HonuaFeatureLockedCode);

    private static bool IsCommitUnknown(FeatureEditError? error)
        => error is { CommitUnknown: true } or { Code: CommitOutcomeUnknownCode or HonuaCommitOutcomeUnknownCode };

    private static bool IsConflict(HonuaException exception)
        => exception.HttpStatus is 409 or 412
            || exception.FailureKind == HonuaFailureKind.Conflict
            || EditDelivery.ReadCode(exception) is UpdateConflictCode or HonuaUpdateConflictCode;

    // An answer that could not be read, a failure without a code, or a refusal after a lost reply does not say whether
    // the edit was applied.
    private static bool IsCommitUnknown(HonuaException exception)
        => EditDelivery.ReadCode(exception) switch
        {
            CommitOutcomeUnknownCode or HonuaCommitOutcomeUnknownCode => true,
            null when exception.HttpStatus is >= 200 and < 300 => true,
            _ => exception.WriteMayHaveCommitted
                && (exception.FailureKind is HonuaFailureKind.InvalidResponse or HonuaFailureKind.Conflict || !IsRetryable(exception)),
        };

    // A server refuses a second request with the key of one that is still running or whose outcome it does not know.
    private static bool MayStillRun(EditUpload upload, Exception exception)
        => upload.Client is IHonuaIdempotentFeatureEditClient
            && exception is HonuaException answer
            && IsConflict(answer)
            && (upload.Request.Adds.Count > 0
                || (answer.HttpStatus != 412 && EditDelivery.ReadCode(answer) is not (412 or UpdateConflictCode or HonuaUpdateConflictCode)));

    // An SDK exception classifies its own failure. Any other exception is as transient as its cause.
    private static bool IsRetryableSyncException(Exception? exception)
        => exception switch
        {
            null => false,
            HonuaException failure => IsRetryable(failure),
            HttpRequestException or IOException or TimeoutException or OperationCanceledException or ExecutionRejectedException => true,
            _ => IsRetryableSyncException(exception.InnerException),
        };

    // A sign-in or a permission can be restored, so an edit waits for it instead of being refused.
    private static bool KeepsEditQueued(Exception exception)
        => IsRetryableSyncException(exception) || (exception is HonuaException failure && EditDelivery.IsOutage(failure));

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
            >= 200 and < 300 => EditDelivery.ReadCode(exception) is not (null or FeatureLockedCode or HonuaFeatureLockedCode or EditDelivery.HttpLocked),
            >= 400 and < 500 and not EditDelivery.HttpLocked => true,
            _ => false,
        };

    private static string FormatException(Exception exception)
    {
        var messages = new List<string>();
        for (var cause = exception; cause is not null; cause = cause.InnerException)
        {
            if (!messages.Exists(message => message.Contains(cause.Message, StringComparison.Ordinal)))
            {
                messages.Add(cause.Message);
            }
        }

        return string.Join(" ", messages);
    }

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

        // The server answered that it did not apply the edit, and can repeat that answer to the same idempotency key.
        public bool WasRefused { get; init; }

        // The server refused the add, but its answer does not rule out that it stored the feature.
        public bool IsUnclearRefusal { get; init; }

        public bool MayBeApplied { get; init; }

        public bool FeatureIsGone { get; init; }

        public bool LacksPermission { get; init; }

        // What the journal holds after this send; null when the edit was not sent.
        public OfflineEditDelivery? Delivery { get; init; }

        // Other edits of the same source would probably not get an answer either.
        public bool SuggestsOutage => Outcome == UploadEvaluationOutcome.Unanswered && !LacksPermission;

        public static UploadEvaluation Success(FeatureEditResponse response) =>
            new(UploadEvaluationOutcome.Success, null, null) { Response = response };

        public static UploadEvaluation Conflict(string reason, FeatureEditError? error) =>
            new(UploadEvaluationOutcome.Conflict, reason, error);

        public static UploadEvaluation RequiresReview(string reason, FeatureEditError? error) =>
            new(UploadEvaluationOutcome.RequiresReview, reason, error);

        public static UploadEvaluation Retryable(string reason, FeatureEditError? error) =>
            new(EditDelivery.IsAnswered(error) ? UploadEvaluationOutcome.RetryableFailure : UploadEvaluationOutcome.Unanswered, reason, error)
            {
                LacksPermission = error is { Code: EditDelivery.HttpForbidden },
            };

        public static UploadEvaluation Retryable(Exception failure) =>
            new(EditDelivery.IsAnswered(failure) ? UploadEvaluationOutcome.RetryableFailure : UploadEvaluationOutcome.Unanswered, FormatException(failure), null)
            {
                MayBeApplied = EditDelivery.MayBeApplied(failure),
                LacksPermission = failure is HonuaException { HttpStatus: EditDelivery.HttpForbidden } or HonuaException { FailureKind: HonuaFailureKind.Authorization },
            };

        // A defect can repeat every time, so it uses up the attempts of the edit.
        public static UploadEvaluation Unexpected(Exception failure) =>
            Retryable(failure) with { Outcome = UploadEvaluationOutcome.RetryableFailure };

        public static UploadEvaluation Fatal(string reason, FeatureEditError? error = null) =>
            new(UploadEvaluationOutcome.FatalFailure, reason, error);
    }

    private enum UploadEvaluationOutcome
    {
        Success,
        Conflict,
        RequiresReview,
        RetryableFailure,
        Unanswered,
        FatalFailure,
    }
}
