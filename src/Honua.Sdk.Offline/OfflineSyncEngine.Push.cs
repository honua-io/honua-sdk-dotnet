// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Security.Cryptography;
using System.Text;
using Honua.Sdk.Abstractions;
using Honua.Sdk.Abstractions.Features;
using Honua.Sdk.Offline.Abstractions;

namespace Honua.Sdk.Offline;

public sealed partial class OfflineSyncEngine
{
    /// <summary>Pushes pending local edits to the provider using at-least-once delivery unless idempotent edits are enabled.</summary>
    public async Task<OfflinePushResult> PushAsync(string packageId, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(packageId);

        var pending = await _changeJournal.GetPendingAsync(packageId, _options.BatchSize, cancellationToken).ConfigureAwait(false);
        var failures = new List<OfflineSyncFailure>();
        var succeeded = 0;
        var conflicts = 0;
        var retryableFailures = 0;
        var fatalFailures = 0;

        LogPushStarted(_logger, packageId, pending.Count);

        for (var index = 0; index < pending.Count; index++)
        {
            var operation = pending[index];
            cancellationToken.ThrowIfCancellationRequested();

            var outcome = await ProcessPendingOperationAsync(packageId, pending, index, cancellationToken).ConfigureAwait(false);
            succeeded += outcome.Succeeded;
            conflicts += outcome.Conflicts;
            retryableFailures += outcome.RetryableFailures;
            fatalFailures += outcome.FatalFailures;
            failures.AddRange(outcome.Failures);
        }

        return new OfflinePushResult
        {
            PackageId = packageId,
            Loaded = pending.Count,
            Succeeded = succeeded,
            Conflicts = conflicts,
            RetryableFailures = retryableFailures,
            FatalFailures = fatalFailures,
            Failures = failures,
        };
    }

    private async Task<UploadApplicationResult> ProcessPendingOperationAsync(
        string packageId,
        IReadOnlyList<OfflineChangeJournalEntry> pending,
        int index,
        CancellationToken cancellationToken)
    {
        var operation = pending[index];
        if (operation.AttemptCount >= _options.MaxAttempts)
        {
            LogPushOperationMaxAttempts(
                _logger,
                operation.PackageId,
                operation.SourceId,
                operation.OperationId,
                operation.AttemptCount,
                _options.MaxAttempts);
            await _changeJournal.MarkFailedAsync(operation.OperationId, MaxAttemptsReason, cancellationToken).ConfigureAwait(false);
            return UploadApplicationResult.FatalFailure(ToFatalFailure(operation, MaxAttemptsReason));
        }

        try
        {
            var upload = await UploadOperationAsync(operation, EditWriteMode.Normal, cancellationToken).ConfigureAwait(false);
            return await ApplyUploadOutcomeAsync(operation, upload, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            LogPushCanceled(_logger, packageId, operation.OperationId);
            await ReleasePendingOperationsAsync(pending, index).ConfigureAwait(false);
            throw;
        }
        catch (Exception ex) when (IsRetryableSyncException(ex))
        {
            var diagnostic = FormatException(ex);
            LogPushOperationRetryableException(_logger, ex, operation.PackageId, operation.SourceId, operation.OperationId);
            await MarkRetryAsync(operation, diagnostic, cancellationToken).ConfigureAwait(false);
            return UploadApplicationResult.RetryableFailure(ToRetryableFailure(operation, diagnostic));
        }
        catch (HonuaException ex) when (_idempotentEditClient is not null)
        {
            return await RecordKeyedUploadFailureAsync(operation, ex, cancellationToken).ConfigureAwait(false);
        }
    }

    private async Task<UploadApplicationResult> RecordKeyedUploadFailureAsync(
        OfflineChangeJournalEntry operation,
        HonuaException exception,
        CancellationToken cancellationToken)
    {
        var diagnostic = FormatException(exception);
        if (exception.Retryable || exception.FailureKind == HonuaFailureKind.Unknown)
        {
            await MarkRetryAsync(operation, diagnostic, cancellationToken).ConfigureAwait(false);
            return UploadApplicationResult.RetryableFailure(ToRetryableFailure(operation, diagnostic));
        }

        await _changeJournal.MarkFailedAsync(operation.OperationId, diagnostic, cancellationToken).ConfigureAwait(false);
        return UploadApplicationResult.FatalFailure(ToFatalFailure(operation, diagnostic));
    }

    private async Task<UploadApplicationResult> ApplyUploadOutcomeAsync(
        OfflineChangeJournalEntry operation,
        UploadEvaluation upload,
        CancellationToken cancellationToken)
    {
        if (upload.Response is { } response)
        {
            await _changeJournal.MarkUploadedAsync(operation.OperationId, response, cancellationToken).ConfigureAwait(false);
            LogPushOperationSucceeded(_logger, operation.PackageId, operation.SourceId, operation.OperationId);
            return UploadApplicationResult.Success;
        }

        if (upload.Outcome == UploadEvaluationOutcome.Conflict)
        {
            return await HandleConflictAsync(operation, upload, cancellationToken).ConfigureAwait(false);
        }

        if (upload.Outcome == UploadEvaluationOutcome.RetryableFailure)
        {
            var reason = upload.Reason ?? "retryable upload failure";
            LogPushOperationRetryableProviderFailure(_logger, operation.PackageId, operation.SourceId, operation.OperationId, reason);
            await MarkRetryAsync(operation, reason, cancellationToken).ConfigureAwait(false);
            return UploadApplicationResult.RetryableFailure(ToRetryableFailure(operation, reason));
        }

        var fatalReason = upload.Reason ?? "fatal upload failure";
        LogPushOperationFatalProviderFailure(_logger, operation.PackageId, operation.SourceId, operation.OperationId, fatalReason);
        await _changeJournal.MarkFailedAsync(operation.OperationId, fatalReason, cancellationToken).ConfigureAwait(false);
        return UploadApplicationResult.FatalFailure(ToFatalFailure(operation, fatalReason));
    }

    private async Task<UploadEvaluation> UploadOperationAsync(
        OfflineChangeJournalEntry operation,
        EditWriteMode writeMode,
        CancellationToken cancellationToken)
    {
        var requestResult = TryCreateEditRequest(operation, writeMode);
        if (requestResult.FailureReason is not null)
        {
            return UploadEvaluation.Fatal(requestResult.FailureReason);
        }

        var writeKind = writeMode == EditWriteMode.Forced ? "forced" : "initial";
        var response = _idempotentEditClient is null
            ? await _editClient.ApplyEditsAsync(requestResult.Request, cancellationToken).ConfigureAwait(false)
            : await _idempotentEditClient.ApplyIdempotentEditsAsync(
                requestResult.Request, BuildIdempotencyKey(operation, writeKind), cancellationToken).ConfigureAwait(false);

        if (_idempotentEditClient is not null && response.Succeeded &&
            (response.AddResults.Count != requestResult.Request.Adds.Count ||
             response.UpdateResults.Count != requestResult.Request.Updates.Count ||
             response.DeleteResults.Count != requestResult.Request.DeleteIds.Count + requestResult.Request.DeleteObjectIds.Count ||
             response.PatchResults.Count != 0))
        {
            return UploadEvaluation.Retryable("provider did not return a complete edit receipt", null);
        }

        if (response.Succeeded)
        {
            return UploadEvaluation.Success(response);
        }

        var error = FindFirstError(response);
        var reason = error?.Message ?? response.Error?.Message ?? "provider rejected edit batch";
        if (IsConflict(error))
        {
            return UploadEvaluation.Conflict(reason, error);
        }

        if (IsRetryable(error))
        {
            return UploadEvaluation.Retryable(reason, error);
        }

        return UploadEvaluation.Fatal(reason, error);
    }

    private static string BuildIdempotencyKey(OfflineChangeJournalEntry operation, string writeKind)
    {
        var identity = Encoding.UTF8.GetBytes(FormattableString.Invariant(
            $"{operation.PackageId.Length}:{operation.PackageId}{operation.SourceId.Length}:{operation.SourceId}{operation.OperationId.Length}:{operation.OperationId}{writeKind}"));
        return "offline-edit-v1-" + Convert.ToHexString(SHA256.HashData(identity));
    }

    private static EditRequestBuildResult TryCreateEditRequest(OfflineChangeJournalEntry operation, EditWriteMode writeMode)
    {
        var forceWrite = writeMode == EditWriteMode.Forced;
        return operation.OperationKind switch
        {
            OfflineEditOperationKind.Add when operation.Feature is not null => new EditRequestBuildResult(new FeatureEditRequest
            {
                Source = operation.Source,
                Adds = [operation.Feature],
                RollbackOnFailure = false,
                ForceWrite = forceWrite,
            }),
            OfflineEditOperationKind.Update when operation.Feature is not null => new EditRequestBuildResult(new FeatureEditRequest
            {
                Source = operation.Source,
                Updates = [operation.Feature],
                RollbackOnFailure = false,
                ForceWrite = forceWrite,
            }),
            OfflineEditOperationKind.Delete when operation.DeleteIds.Count > 0 || operation.DeleteObjectIds.Count > 0 =>
                new EditRequestBuildResult(new FeatureEditRequest
                {
                    Source = operation.Source,
                    DeleteIds = operation.DeleteIds,
                    DeleteObjectIds = operation.DeleteObjectIds,
                    RollbackOnFailure = false,
                    ForceWrite = forceWrite,
                }),
            OfflineEditOperationKind.Add => new EditRequestBuildResult("add operation requires a feature payload"),
            OfflineEditOperationKind.Update => new EditRequestBuildResult("update operation requires a feature payload"),
            OfflineEditOperationKind.Delete => new EditRequestBuildResult("delete operation requires feature identifiers"),
            _ => new EditRequestBuildResult("unsupported offline operation kind"),
        };
    }

    private async Task MarkRetryAsync(OfflineChangeJournalEntry operation, string reason, CancellationToken cancellationToken)
    {
        await _changeJournal.MarkRetryAsync(new OfflineRetryCheckpoint
        {
            OperationId = operation.OperationId,
            PackageId = operation.PackageId,
            SourceId = operation.SourceId,
            AttemptCount = operation.AttemptCount + 1,
            RetryAfterUtc = DateTimeOffset.UtcNow + _options.RetryDelay,
            Reason = reason,
        }, cancellationToken).ConfigureAwait(false);
    }

    private async Task ReleasePendingOperationsAsync(IReadOnlyList<OfflineChangeJournalEntry> pending, int startIndex)
    {
        for (var i = startIndex; i < pending.Count; i++)
        {
            await _changeJournal.MarkPendingAsync(pending[i].OperationId, CancellationToken.None).ConfigureAwait(false);
        }
    }
}
