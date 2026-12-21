// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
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

        if (upload.Outcome == UploadEvaluationOutcome.RequiresReview)
        {
            return await RecordConflictAsync(operation, upload, cancellationToken).ConfigureAwait(false);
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

        var isPatch = operation.OperationKind == OfflineEditOperationKind.Patch;
        if (isPatch && !_editClient.EditCapabilities.SupportsPatches)
        {
            return UploadEvaluation.Fatal("provider does not support merge patches");
        }

        var writeKind = writeMode == EditWriteMode.Forced ? "forced" : "initial";
        FeatureEditResponse response;
        try
        {
            response = _idempotentEditClient is null
                ? await _editClient.ApplyEditsAsync(requestResult.Request, cancellationToken).ConfigureAwait(false)
                : await _idempotentEditClient.ApplyIdempotentEditsAsync(
                    requestResult.Request, BuildIdempotencyKey(operation, writeKind), cancellationToken).ConfigureAwait(false);
        }
        catch (ArgumentException ex)
        {
            return UploadEvaluation.Fatal(ex.Message);
        }
        catch (NotSupportedException ex) when (isPatch || writeMode == EditWriteMode.Forced)
        {
            // A provider can support patches for only some sources, or reject a forced retry.
            return writeMode == EditWriteMode.Forced
                ? UploadEvaluation.Conflict(ex.Message, null)
                : UploadEvaluation.Fatal(ex.Message);
        }

        return EvaluateEditReceipt(requestResult.Request, response);
    }

    private UploadEvaluation EvaluateEditReceipt(FeatureEditRequest request, FeatureEditResponse response)
    {
        var error = FindFirstError(response);
        if (response.Succeeded)
        {
            if (error is null &&
                response.AddResults.Count == request.Adds.Count &&
                response.UpdateResults.Count == request.Updates.Count &&
                response.DeleteResults.Count == request.DeleteIds.Count + request.DeleteObjectIds.Count &&
                response.PatchResults.Count == request.Patches.Count)
            {
                return UploadEvaluation.Success(response);
            }

            // An unkeyed insert may have committed. Replaying it could duplicate the feature.
            const string incompleteReceipt = "provider did not return a complete edit receipt";
            return _idempotentEditClient is null && request.Adds.Count > 0
                ? UploadEvaluation.RequiresReview($"{incompleteReceipt}. Reconcile the add before retrying.")
                : UploadEvaluation.Retryable(incompleteReceipt, null);
        }

        var reason = error?.Message ?? "provider rejected edit batch";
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
        var request = new FeatureEditRequest
        {
            Source = operation.Source,
            RollbackOnFailure = false,
            ForceWrite = writeMode == EditWriteMode.Forced,
        };
        return operation.OperationKind switch
        {
            OfflineEditOperationKind.Add when operation.Feature is not null =>
                new EditRequestBuildResult(request with { Adds = [operation.Feature] }),
            OfflineEditOperationKind.Update when operation.Feature is not null =>
                new EditRequestBuildResult(request with { Updates = [operation.Feature] }),
            OfflineEditOperationKind.Patch when operation.Patch is { } patch &&
                (!string.IsNullOrWhiteSpace(patch.Id) || patch.ObjectId.HasValue) &&
                patch.Patch.ValueKind != JsonValueKind.Undefined =>
                new EditRequestBuildResult(request with { Patches = [patch] }),
            OfflineEditOperationKind.Delete when operation.DeleteIds.Count > 0 || operation.DeleteObjectIds.Count > 0 =>
                new EditRequestBuildResult(request with { DeleteIds = operation.DeleteIds, DeleteObjectIds = operation.DeleteObjectIds }),
            OfflineEditOperationKind.Add => new EditRequestBuildResult("add operation requires a feature payload"),
            OfflineEditOperationKind.Update => new EditRequestBuildResult("update operation requires a feature payload"),
            OfflineEditOperationKind.Patch => new EditRequestBuildResult("patch operation requires a feature identifier and merge document"),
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
