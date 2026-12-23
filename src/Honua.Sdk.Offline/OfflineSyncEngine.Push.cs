// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Globalization;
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

        var order = new UnsentEditOrder(await _changeJournal.GetUnsentAsync(packageId, cancellationToken).ConfigureAwait(false));
        var pending = await _changeJournal.GetPendingAsync(packageId, _options.BatchSize, cancellationToken).ConfigureAwait(false);
        var failures = new List<OfflineSyncFailure>();
        var succeeded = 0;
        var conflicts = 0;
        var retryableFailures = 0;
        var fatalFailures = 0;

        LogPushStarted(_logger, packageId, pending.Count);

        for (var index = 0; index < pending.Count; index++)
        {
            if (order.MustWait(pending[index]))
            {
                await _changeJournal.MarkPendingAsync(pending[index].OperationId, CancellationToken.None).ConfigureAwait(false);
                continue;
            }

            var outcome = await ProcessPendingOperationAsync(pending, index, cancellationToken).ConfigureAwait(false);
            if (outcome.LeavesJournal)
            {
                order.Settle(pending[index]);
            }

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
        IReadOnlyList<OfflineChangeJournalEntry> pending,
        int index,
        CancellationToken cancellationToken)
    {
        var operation = pending[index];
        var firstPending = index;
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            var result = await ApplyPendingOperationAsync(operation, cancellationToken).ConfigureAwait(false);
            // The journal has finalized this claim, even if the optional copy fails.
            firstPending++;
            if (result.RecordedConflict is { } conflict && _conflictStore is not null)
            {
                await _conflictStore.SaveConflictAsync(conflict, cancellationToken).ConfigureAwait(false);
            }

            return result;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            LogPushCanceled(_logger, operation.PackageId, operation.OperationId);
            await ReleasePendingOperationsAsync(pending, firstPending).ConfigureAwait(false);
            throw;
        }
        catch
        {
            await ReleasePendingOperationsAsync(pending, index + 1).ConfigureAwait(false);
            throw;
        }
    }

    private async Task<UploadApplicationResult> ApplyPendingOperationAsync(
        OfflineChangeJournalEntry operation,
        CancellationToken cancellationToken)
    {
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

        var upload = await UploadOperationAsync(operation, EditWriteMode.Normal, cancellationToken).ConfigureAwait(false);
        return await ApplyUploadOutcomeAsync(operation, upload, cancellationToken).ConfigureAwait(false);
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

        return await SendEditAsync(operation, requestResult.Request, cancellationToken).ConfigureAwait(false);
    }

    private async Task<UploadEvaluation> SendEditAsync(
        OfflineChangeJournalEntry operation,
        FeatureEditRequest request,
        CancellationToken cancellationToken)
    {
        FeatureEditResponse response;
        try
        {
            response = await ApplyProviderEditsAsync(operation, request, cancellationToken).ConfigureAwait(false);
        }
        catch (HonuaException ex) when (ex.HttpStatus == 409 || ex.FailureKind == HonuaFailureKind.Conflict)
        {
            return UploadEvaluation.Conflict(ex.Message, new FeatureEditError { Code = 409, Message = ex.Message });
        }
        catch (Exception ex) when (IsRetryableSyncException(ex))
        {
            LogPushOperationRetryableException(_logger, ex, operation.PackageId, operation.SourceId, operation.OperationId);
            return UploadEvaluation.Retryable(FormatException(ex), null);
        }
        catch (HonuaException ex) when (_idempotentEditClient is not null)
        {
            return ex.FailureKind == HonuaFailureKind.Unknown
                ? UploadEvaluation.Retryable(FormatException(ex), null)
                : UploadEvaluation.Fatal(FormatException(ex));
        }
        catch (ArgumentException ex)
        {
            return request.Adds.Count == 0 && ex.ParamName is "request" or "feature" or "patch"
                ? UploadEvaluation.Fatal(ex.Message)
                : IncompleteReceipt(request, new FeatureEditError { Message = ex.Message, CommitUnknown = true });
        }
        catch (NotSupportedException ex) when (request.Patches.Count > 0 || request.ForceWrite)
        {
            return request.ForceWrite ? UploadEvaluation.Conflict(ex.Message, null) : UploadEvaluation.Fatal(ex.Message);
        }

        return EvaluateEditReceipt(request, response);
    }

    private Task<FeatureEditResponse> ApplyProviderEditsAsync(
        OfflineChangeJournalEntry operation,
        FeatureEditRequest request,
        CancellationToken cancellationToken)
    {
        var writeKind = request.ForceWrite ? "forced" : "initial";
        return _idempotentEditClient is null
            ? _editClient.ApplyEditsAsync(request, cancellationToken)
            : _idempotentEditClient.ApplyIdempotentEditsAsync(
                request, BuildIdempotencyKey(operation, writeKind), cancellationToken);
    }

    private UploadEvaluation EvaluateEditReceipt(FeatureEditRequest request, FeatureEditResponse response)
    {
        var error = FindFirstError(response);
        if (response.Succeeded && error is null && ReceiptsMatch(request, response))
        {
            return UploadEvaluation.Success(response);
        }

        if (response.Succeeded || HasUnknownCommit(response) ||
            (request.Adds.Count > 0 && response.AddResults.Any(result => result.Succeeded)))
        {
            return IncompleteReceipt(request, error);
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

    private UploadEvaluation IncompleteReceipt(FeatureEditRequest request, FeatureEditError? error)
    {
        const string reason = "provider did not return a complete edit receipt";
        return _idempotentEditClient is null && request.Adds.Count > 0
            ? UploadEvaluation.RequiresReview($"{reason}. Reconcile the add before retrying.", error)
            : UploadEvaluation.Retryable(reason, error);
    }

    private static bool HasUnknownCommit(FeatureEditResponse response)
        => response.Error?.CommitUnknown == true ||
           response.AddResults.Concat(response.UpdateResults).Concat(response.DeleteResults).Concat(response.PatchResults)
               .Any(result => result.Error?.CommitUnknown == true);

    private static bool ReceiptsMatch(FeatureEditRequest request, FeatureEditResponse response)
        => response.AddResults.Count == request.Adds.Count &&
           response.UpdateResults.Count == request.Updates.Count &&
           response.PatchResults.Count == request.Patches.Count &&
           DeleteReceiptsMatch(request, response.DeleteResults);

    private static bool DeleteReceiptsMatch(FeatureEditRequest request, IReadOnlyList<FeatureEditResult> deletes)
    {
        if (deletes.Count != request.DeleteObjectIds.Count + request.DeleteIds.Count)
        {
            return false;
        }

        if (deletes.All(result => result.ObjectId is null && result.Id is null))
        {
            return true;
        }

        var stringIds = deletes.All(result => result.ObjectId.HasValue)
            ? request.DeleteIds.Select(FeatureIdentity.NormalizeObjectId)
            : request.DeleteIds;
        var expected = stringIds.Concat(request.DeleteObjectIds.Select(id => id.ToString(CultureInfo.InvariantCulture)));
        var actual = deletes.Select(result => result.ObjectId?.ToString(CultureInfo.InvariantCulture) ?? result.Id);
        return expected.Order(StringComparer.Ordinal).SequenceEqual(actual.Order(StringComparer.Ordinal));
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
