// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Runtime.ExceptionServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Honua.Sdk.Abstractions;
using Honua.Sdk.Abstractions.Features;
using Honua.Sdk.Offline.Abstractions;

namespace Honua.Sdk.Offline;

public sealed partial class OfflineSyncEngine
{
    /// <summary>Sends every pending local edit to the provider, with an idempotency key when the client supports one, until none is left to send or the server stops accepting edits.</summary>
    public Task<OfflinePushResult> PushAsync(string packageId, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(packageId);
        return PushAsync(packageId, new Dictionary<string, string>(), cancellationToken);
    }

    private async Task<OfflinePushResult> PushAsync(
        string packageId,
        Dictionary<string, string> sourceProtocols,
        CancellationToken cancellationToken)
    {
        LogPushStarted(_logger, packageId);
        var run = new OfflinePushRun(_options.BatchSize, sourceProtocols);
        try
        {
            bool mayHaveMore;
            do
            {
                mayHaveMore = await PushBatchAsync(run, packageId, cancellationToken).ConfigureAwait(false);
            }
            while (mayHaveMore);

            await PushPostponedAsync(run, packageId, cancellationToken).ConfigureAwait(false);
        }
        catch
        {
            // The error that ended the push says more than a claim that could not be released afterwards.
            await TryReleaseClaimsAsync(packageId, run).ConfigureAwait(false);
            throw;
        }

        var releaseFailure = await TryReleaseClaimsAsync(packageId, run).ConfigureAwait(false);
        cancellationToken.ThrowIfCancellationRequested();
        releaseFailure?.Throw();
        var remaining = await _changeJournal.GetUnsentAsync(packageId, cancellationToken).ConfigureAwait(false);
        var failed = await _changeJournal.GetFailedAsync(packageId, cancellationToken).ConfigureAwait(false);
        return run.ToResult(packageId, remaining.Count, failed.Count);
    }

    private async Task<bool> PushBatchAsync(OfflinePushRun run, string packageId, CancellationToken cancellationToken)
    {
        var claimSize = run.ClaimSize;
        var claimed = await ClaimBatchAsync(run, packageId, cancellationToken).ConfigureAwait(false);
        await SendInOrderAsync(run, claimed, cancellationToken).ConfigureAwait(false);
        return run.MayHaveMore(claimed, claimSize);
    }

    // Edits that got no answer in an earlier push are sent last, the ones tried longest ago first,
    // so that they cannot use up every push before the other edits are reached.
    private async Task PushPostponedAsync(OfflinePushRun run, string packageId, CancellationToken cancellationToken)
    {
        if (!run.TryStartPostponed())
        {
            return;
        }

        // Claiming the edits again reads the identifiers that the journal has replaced since.
        (await TryReleaseClaimsAsync(packageId, run).ConfigureAwait(false))?.Throw();
        var claimed = await ClaimBatchAsync(run, packageId, cancellationToken).ConfigureAwait(false);
        await SendInOrderAsync(run, OfflinePushRun.OrderByLastTry(claimed), cancellationToken).ConfigureAwait(false);
    }

    private async Task<IReadOnlyList<OfflineChangeJournalEntry>> ClaimBatchAsync(
        OfflinePushRun run, string packageId, CancellationToken cancellationToken)
    {
        var claimed = await _changeJournal.GetPendingAsync(packageId, run.ClaimSize, cancellationToken).ConfigureAwait(false);
        run.Claim(claimed);
        // Reading after the claim shows earlier edits that another run has claimed in the meantime.
        var unsent = await _changeJournal.GetUnsentAsync(packageId, cancellationToken).ConfigureAwait(false);
        EnsureClients(unsent.Concat(claimed).Select(run.WithProtocol).ToArray());
        run.StartBatch(unsent);
        return claimed;
    }

    private async Task SendInOrderAsync(
        OfflinePushRun run, IEnumerable<OfflineChangeJournalEntry> claimed, CancellationToken cancellationToken)
    {
        foreach (var claimedEdit in claimed)
        {
            var edit = run.WithServerIds(run.WithProtocol(claimedEdit));
            if (run.TryStart(edit))
            {
                run.Record(edit, await ProcessPendingOperationAsync(run, edit, cancellationToken).ConfigureAwait(false));
            }
        }
    }

    private void EnsureClients(OfflineChangeJournalEntry[] edits)
    {
        foreach (var source in edits.Select(edit => edit.Source).Distinct())
        {
            GetEditClient(source);
        }

        foreach (var source in edits.Where(IsNamedByAttribute).Select(edit => edit.Source).Distinct())
        {
            EnsureObjectIdFieldCanBeRead(source);
        }

        var checkedEdits = edits.Where(edit => edit.BaseFeatures.Count > 0 && MustCheckServer(edit));
        foreach (var source in checkedEdits.Select(edit => edit.Source).Distinct())
        {
            _queryClients.GetFor(source);
        }
    }

    private void EnsureObjectIdFieldCanBeRead(FeatureSource source)
    {
        try
        {
            _queryClients.GetFor(source);
        }
        catch (HonuaConfigurationException ex)
        {
            throw new HonuaConfigurationException($"{AttributeNameNeedsQuery} {ex.Message}", ex);
        }
    }

    private IHonuaFeatureEditClient GetEditClient(FeatureSource source)
    {
        var client = _editClients.GetFor(source);
        return client is IHonuaIdempotentFeatureEditClient || !_options.RequireIdempotentEdits
            ? client
            : throw new HonuaConfigurationException(
                $"{nameof(OfflineSyncEngineOptions.RequireIdempotentEdits)} is set, but the edit client '{client.ProviderName}' does not support idempotency keys.");
    }

    private async Task<UploadApplicationResult> ProcessPendingOperationAsync(
        OfflinePushRun run,
        OfflineChangeJournalEntry operation,
        CancellationToken cancellationToken)
    {
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            var result = await ApplyPendingOperationAsync(run, operation, cancellationToken).ConfigureAwait(false);
            // The journal has finalized this claim, even if the optional copy fails.
            run.CloseClaim(operation.OperationId);
            if (result.RecordedConflict is { } conflict && _conflictStore is not null)
            {
                // The journal holds this conflict even when the run was canceled, so its copy must follow.
                await _conflictStore.SaveConflictAsync(conflict, CancellationToken.None).ConfigureAwait(false);
            }

            return result;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            LogPushCanceled(_logger, operation.PackageId, operation.OperationId);
            throw;
        }
        catch
        {
            // The provider may have committed this edit, so it must not be sent again right away.
            run.CloseClaim(operation.OperationId);
            throw;
        }
    }

    private async Task<UploadApplicationResult> ApplyPendingOperationAsync(
        OfflinePushRun run,
        OfflineChangeJournalEntry operation,
        CancellationToken cancellationToken)
    {
        if (HasForgottenKey(operation))
        {
            const string reason = "The server may have stored this add and no longer knows its idempotency key. Look for the feature before sending the add again.";
            var review = UploadEvaluation.RequiresReview(reason, new FeatureEditError { Message = reason, CommitUnknown = true });
            var recorded = await RecordConflictAsync(operation, review).ConfigureAwait(false);
            await StoreDeliveryAsync(operation, operation.Delivery with { UnconfirmedSinceUtc = null }).ConfigureAwait(false);
            return recorded;
        }

        if (operation.AttemptCount >= _options.MaxAttempts)
        {
            return await FailAtAttemptLimitAsync(operation, lastAnswer: null, cancellationToken).ConfigureAwait(false);
        }

        if (await ReadObjectIdFieldAsync(run, operation, cancellationToken).ConfigureAwait(false) is { } unreadable)
        {
            return await ApplyUploadOutcomeAsync(operation, unreadable, cancellationToken).ConfigureAwait(false);
        }

        var named = run.WithServerIds(FeatureIdentity.NameByObjectId(operation, run.ObjectIdFields.GetValueOrDefault(operation.Source)));
        var upload = await CheckServerAsync(named, cancellationToken).ConfigureAwait(false)
            ?? await UploadOperationAsync(named, EditWriteMode.Normal, cancellationToken).ConfigureAwait(false);
        var settled = await SettleMissingFeatureAsync(named, upload, cancellationToken).ConfigureAwait(false);
        return await ApplyUploadOutcomeAsync(named, settled, cancellationToken).ConfigureAwait(false);
    }

    private async Task<UploadApplicationResult> FailAtAttemptLimitAsync(
        OfflineChangeJournalEntry operation, string? lastAnswer, CancellationToken cancellationToken)
    {
        LogPushOperationMaxAttempts(
            _logger,
            operation.PackageId,
            operation.SourceId,
            operation.OperationId,
            operation.AttemptCount,
            _options.MaxAttempts);
        var reason = lastAnswer is null ? MaxAttemptsReason : $"{MaxAttemptsReason}. The last answer was: {lastAnswer}";
        await _changeJournal.MarkFailedAsync(operation.OperationId, reason, cancellationToken).ConfigureAwait(false);
        return UploadApplicationResult.FatalFailure(ToFatalFailure(operation, reason));
    }

    private bool HasForgottenKey(OfflineChangeJournalEntry operation)
        => operation.Delivery.UnconfirmedSinceUtc is { } since && _options.Clock.GetUtcNow() - since >= _options.IdempotencyKeyLifetime;

    private async Task<UploadApplicationResult> ApplyUploadOutcomeAsync(
        OfflineChangeJournalEntry operation,
        UploadEvaluation upload,
        CancellationToken cancellationToken)
    {
        if (upload.Response is { } response)
        {
            await _changeJournal.MarkUploadedAsync(operation.OperationId, response, cancellationToken).ConfigureAwait(false);
            LogPushOperationSucceeded(_logger, operation.PackageId, operation.SourceId, operation.OperationId);
            return UploadApplicationResult.Success with { AddedFeature = response.AddResults is [var added, ..] ? added : null };
        }

        if (upload.Outcome == UploadEvaluationOutcome.RequiresReview)
        {
            return await RecordConflictAsync(operation, upload).ConfigureAwait(false);
        }

        if (upload.Outcome == UploadEvaluationOutcome.Conflict)
        {
            return await HandleConflictAsync(operation, upload, cancellationToken).ConfigureAwait(false);
        }

        if (upload.Outcome is UploadEvaluationOutcome.RetryableFailure or UploadEvaluationOutcome.Unanswered)
        {
            var reason = upload.Reason ?? "retryable upload failure";
            LogPushOperationRetryableProviderFailure(_logger, operation.PackageId, operation.SourceId, operation.OperationId, reason);
            var attempted = upload.Outcome == UploadEvaluationOutcome.Unanswered
                ? operation
                : operation with { AttemptCount = operation.AttemptCount + 1 };
            if (attempted.AttemptCount > operation.AttemptCount && attempted.AttemptCount >= _options.MaxAttempts)
            {
                return await FailAtAttemptLimitAsync(attempted, reason, cancellationToken).ConfigureAwait(false);
            }

            if (upload.SuggestsOutage)
            {
                await StoreDeliveryAsync(
                    operation, (upload.Delivery ?? operation.Delivery) with { LastUnansweredUtc = _options.Clock.GetUtcNow() }).ConfigureAwait(false);
            }

            await MarkRetryAsync(attempted, reason, cancellationToken).ConfigureAwait(false);
            return UploadApplicationResult.RetryableFailure(ToRetryableFailure(operation, reason)) with
            {
                SuggestsOutage = upload.SuggestsOutage,
            };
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

        var upload = new EditUpload(operation, requestResult.Request, GetEditClient(operation.Source));
        var delivery = operation.Delivery;
        if (IsKeyedAdd(upload) && delivery.UnconfirmedSinceUtc is null)
        {
            // The app can stop while the add is on its way, so the time must be stored before.
            delivery = delivery with { UnconfirmedSinceUtc = _options.Clock.GetUtcNow() };
            await _changeJournal.StoreDeliveryAsync(operation.OperationId, delivery, cancellationToken).ConfigureAwait(false);
        }

        var evaluation = await SendEditAsync(upload, cancellationToken).ConfigureAwait(false);
        var next = DeliveryAfter(operation.Delivery, delivery, evaluation) ?? delivery;
        if (next != delivery)
        {
            await StoreDeliveryAsync(operation, next).ConfigureAwait(false);
        }

        // The server repeated its refusal to a known key, so it did not store the add, and only a new key makes it try again.
        return evaluation.IsUnclearRefusal && operation.Delivery.HasUnclearRefusal
            ? await UploadOperationAsync(operation with { Delivery = next }, writeMode, cancellationToken).ConfigureAwait(false)
            : evaluation with { Delivery = next };
    }

    // Null when the add may still be stored on the server without a confirmation.
    private static OfflineEditDelivery? DeliveryAfter(OfflineEditDelivery earlier, OfflineEditDelivery sent, UploadEvaluation evaluation)
        => evaluation switch
        {
            { IsUnclearRefusal: true } when !earlier.HasUnclearRefusal => sent with { HasUnclearRefusal = true },
            { IsUnclearRefusal: true } or { WasRefused: true } => new OfflineEditDelivery { RefusalCount = earlier.RefusalCount + 1 },
            { MayBeApplied: false, Response: null } => earlier,
            _ => null,
        };

    // The answer has arrived, so it is stored even when the caller cancels.
    private Task StoreDeliveryAsync(OfflineChangeJournalEntry operation, OfflineEditDelivery delivery)
        => _changeJournal.StoreDeliveryAsync(operation.OperationId, delivery, CancellationToken.None);

    private async Task<UploadEvaluation> SendEditAsync(EditUpload upload, CancellationToken cancellationToken)
    {
        var (operation, request, _) = upload;
        FeatureEditResponse response;
        try
        {
            response = await ApplyProviderEditsAsync(upload, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException ex) when (
            cancellationToken.IsCancellationRequested && (!IsUnkeyedAdd(upload) || EditDelivery.WasNotApplied(ex)))
        {
            throw;
        }
        catch (HonuaException ex) when (IsCommitUnknown(ex))
        {
            return IncompleteReceipt(upload, new FeatureEditError
            {
                Code = EditDelivery.ReadCode(ex),
                Message = ex.Message,
                CommitUnknown = true,
                Unanswered = !EditDelivery.IsAnswered(ex),
            });
        }
        catch (HonuaException ex) when (IsConflict(ex) && !MayStillRun(upload, ex))
        {
            return UploadEvaluation.Conflict(ex.Message, new FeatureEditError { Code = 409, Message = ex.Message });
        }
        catch (Exception ex) when (IsUnkeyedAdd(upload) && KeepsEditQueued(ex) && !EditDelivery.WasNotApplied(ex))
        {
            return IncompleteReceipt(upload, new FeatureEditError { Message = ex.Message, CommitUnknown = true });
        }
        catch (Exception ex) when (KeepsEditQueued(ex) || MayStillRun(upload, ex))
        {
            LogPushOperationRetryableException(_logger, ex, operation.PackageId, operation.SourceId, operation.OperationId);
            return UploadEvaluation.Retryable(ex);
        }
        catch (HonuaException ex)
        {
            return UploadEvaluation.Fatal(FormatException(ex));
        }
        catch (ArgumentException ex)
        {
            return ex.ParamName is "geometry" || (request.Adds.Count == 0 && ex.ParamName is "request" or "feature")
                ? UploadEvaluation.Fatal(ex.Message)
                : IncompleteReceipt(upload, new FeatureEditError { Message = ex.Message, CommitUnknown = true });
        }
        catch (NotSupportedException ex)
        {
            return request.ForceWrite ? UploadEvaluation.Conflict(ex.Message, null) : UploadEvaluation.Fatal(ex.Message);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return EvaluateUnexpectedFailure(upload, ex);
        }

        return EvaluateEditReceipt(upload, response);
    }

    private UploadEvaluation EvaluateUnexpectedFailure(EditUpload upload, Exception failure)
    {
        if (IsUnkeyedAdd(upload))
        {
            return IncompleteReceipt(upload, new FeatureEditError { Message = failure.Message, CommitUnknown = true });
        }

        var operation = upload.Operation;
        LogPushOperationRetryableException(_logger, failure, operation.PackageId, operation.SourceId, operation.OperationId);
        return UploadEvaluation.Unexpected(failure);
    }

    private static Task<FeatureEditResponse> ApplyProviderEditsAsync(EditUpload upload, CancellationToken cancellationToken)
    {
        var writeKind = upload.Request.ForceWrite ? "forced" : "initial";
        return upload.Client is IHonuaIdempotentFeatureEditClient keyedClient
            ? keyedClient.ApplyIdempotentEditsAsync(
                upload.Request, BuildIdempotencyKey(upload.Operation, writeKind), cancellationToken)
            : upload.Client.ApplyEditsAsync(upload.Request, cancellationToken);
    }

    private static UploadEvaluation EvaluateEditReceipt(EditUpload upload, FeatureEditResponse response)
    {
        var request = upload.Request;
        var error = FindFirstError(response);
        if (response.Succeeded && error is null && ReceiptsMatch(request, response))
        {
            return UploadEvaluation.Success(response);
        }

        if (response.Succeeded || HasUnknownCommit(response) ||
            (request.Adds.Count > 0 && response.AddResults.Any(result => result.Succeeded)) ||
            (IsUnkeyedAdd(upload) && error is { NotSent: false, Code: { } status } && EditDelivery.MayFollowCommit(status)))
        {
            return IncompleteReceipt(upload, error);
        }

        var reason = error?.Message ?? "provider rejected edit batch";
        var mayBeStored = MayBeStoredAdd(request, error);
        if (IsConflict(error))
        {
            return UploadEvaluation.Conflict(reason, error) with { WasRefused = true };
        }

        if (response.UpdateResults.Any(result => IsNotFound(result.Error)))
        {
            return MissingFeature(upload.Operation, reason, error);
        }

        if (IsRetryable(error))
        {
            var held = UploadEvaluation.Retryable(reason, error);
            return error is { NotSent: true } ? held : held with { WasRefused = !mayBeStored, MayBeApplied = mayBeStored };
        }

        return UploadEvaluation.Fatal(reason, error) with
        {
            WasRefused = !mayBeStored,
            MayBeApplied = mayBeStored,
            IsUnclearRefusal = mayBeStored && IsKeyedAdd(upload),
        };
    }

    // Without a known version nothing shows that the server ever had the feature, so the answer is a plain refusal.
    private static UploadEvaluation MissingFeature(OfflineChangeJournalEntry edit, string reason, FeatureEditError? error)
    {
        var evaluation = GetKnownVersions(edit).Count > 0
            ? UploadEvaluation.RequiresReview($"The server no longer has this feature: {reason}", error)
            : UploadEvaluation.Fatal(reason, error);
        return evaluation with { WasRefused = true, FeatureIsGone = true };
    }

    // A server can report an unknown commit without a specific code, and a new key would then store the feature twice.
    private static bool MayBeStoredAdd(FeatureEditRequest request, FeatureEditError? error)
        => request.Adds.Count > 0 && (error?.Code is not { } code || code == UnspecifiedErrorCode || EditDelivery.MayFollowCommit(code));

    private static UploadEvaluation IncompleteReceipt(EditUpload upload, FeatureEditError? error)
    {
        const string reason = "provider did not return a complete edit receipt";
        return IsUnkeyedAdd(upload)
            ? UploadEvaluation.RequiresReview($"{reason}. Reconcile the add before retrying.", error)
            : UploadEvaluation.Retryable(reason, error) with { MayBeApplied = true };
    }

    private static bool IsUnkeyedAdd(EditUpload upload)
        => upload.Request.Adds.Count > 0 && upload.Client is not IHonuaIdempotentFeatureEditClient;

    private static bool IsKeyedAdd(EditUpload upload)
        => upload.Request.Adds.Count > 0 && upload.Client is IHonuaIdempotentFeatureEditClient;

    private static bool HasUnknownCommit(FeatureEditResponse response)
        => IsCommitUnknown(response.Error) ||
           response.AddResults.Concat(response.UpdateResults).Concat(response.DeleteResults)
               .Any(result => IsCommitUnknown(result.Error));

    private static bool ReceiptsMatch(FeatureEditRequest request, FeatureEditResponse response)
        => response.AddResults.Count == request.Adds.Count &&
           response.UpdateResults.Count == request.Updates.Count &&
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

        var haveObjectIds = deletes.All(result => result.ObjectId.HasValue);
        var stringIds = haveObjectIds
            ? request.DeleteIds.Select(id => FeatureIdentity.NormalizeObjectId(WfsResourceId.RemoveTypePrefix(id, request.Source.TypeName)))
            : request.DeleteIds;
        var expected = stringIds.Concat(request.DeleteObjectIds.Select(id => id.ToString(CultureInfo.InvariantCulture)));
        var actual = deletes.Select(result => !haveObjectIds && RepeatsRequestedId(request, result)
            ? result.Id
            : result.ObjectId?.ToString(CultureInfo.InvariantCulture) ?? result.Id);
        return expected.Order(StringComparer.Ordinal).SequenceEqual(actual.Order(StringComparer.Ordinal));
    }

    private static bool RepeatsRequestedId(FeatureEditRequest request, FeatureEditResult result)
        => result.Id is { } id
            && request.DeleteIds.Contains(id)
            && (result.ObjectId is null || result.ObjectId == WfsResourceId.ReadObjectId(id, request.Source.TypeName));

    private static string BuildIdempotencyKey(OfflineChangeJournalEntry operation, string writeKind)
    {
        var refusals = operation.Delivery.RefusalCount is > 0 and var count ? FormattableString.Invariant($":{count}") : "";
        var identity = Encoding.UTF8.GetBytes(FormattableString.Invariant(
            $"{operation.PackageId.Length}:{operation.PackageId}{operation.SourceId.Length}:{operation.SourceId}{operation.OperationId.Length}:{operation.OperationId}{writeKind}{refusals}"));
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
            OfflineEditOperationKind.Update when operation.Feature is { } feature && !FeatureIdentity.HasId(feature) =>
                new EditRequestBuildResult($"update operation must name its feature. {AttributeNameNeedsQuery}"),
            OfflineEditOperationKind.Update when operation.Feature is not null =>
                new EditRequestBuildResult(request with { Updates = [operation.Feature] }),
            OfflineEditOperationKind.Delete when operation.DeleteIds.Count > 0 || operation.DeleteObjectIds.Count > 0 =>
                new EditRequestBuildResult(request with { DeleteIds = operation.DeleteIds, DeleteObjectIds = operation.DeleteObjectIds }),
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
            AttemptCount = operation.AttemptCount,
            RetryAfterUtc = _options.Clock.GetUtcNow() + _options.RetryDelay,
            Reason = reason,
        }, cancellationToken).ConfigureAwait(false);
    }

    [SuppressMessage(
        "Design",
        "CA1031:Do not catch general exception types",
        Justification = "A journal can fail in any way, and the remaining claims must still be released.")]
    private async Task<ExceptionDispatchInfo?> TryReleaseClaimsAsync(string packageId, OfflinePushRun run)
    {
        ExceptionDispatchInfo? firstFailure = null;
        foreach (var operationId in run.OpenClaims.ToArray())
        {
            try
            {
                await _changeJournal.MarkPendingAsync(operationId, CancellationToken.None).ConfigureAwait(false);
                // Another run can claim the edit from now on, so this run must not release it again.
                run.CloseClaim(operationId);
            }
            catch (Exception ex)
            {
                LogPushClaimNotReleased(_logger, ex, packageId, operationId);
                firstFailure ??= ExceptionDispatchInfo.Capture(ex);
            }
        }

        return firstFailure;
    }

    private sealed record EditUpload(
        OfflineChangeJournalEntry Operation,
        FeatureEditRequest Request,
        IHonuaFeatureEditClient Client);
}
