// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Globalization;
using Honua.Sdk.Abstractions;
using Honua.Sdk.Abstractions.Features;
using Honua.Sdk.Offline.Abstractions;

namespace Honua.Sdk.Offline;

public sealed partial class OfflineSyncEngine
{
    private bool MustCheckServer(OfflineChangeJournalEntry edit)
        => edit.OperationKind != OfflineEditOperationKind.Add
            && _options.ConflictStrategy != OfflineConflictStrategy.ClientWins;

    private const string AttributeNameNeedsQuery =
        "An update that names its feature only by the attribute OBJECTID or FID needs a query client for its source and a layer that can be queried, " +
        "because the engine reads there which attribute is the object ID field. Set Id or ObjectId to send the update without them.";

    private static bool IsNamedByAttribute(OfflineChangeJournalEntry edit) => FeatureIdentity.FindObjectIdAttributes(edit).Length > 0;

    // Only the server knows which attribute names the feature. Returns why the name of that field could not be read.
    private async Task<UploadEvaluation?> ReadObjectIdFieldAsync(OfflinePushRun run, OfflineChangeJournalEntry edit, CancellationToken cancellationToken)
    {
        if (!IsNamedByAttribute(edit) || run.ObjectIdFields.ContainsKey(edit.Source))
        {
            return null;
        }

        var unreadable = await ReadServerAsync(
            edit,
            async () =>
            {
                var request = new FeatureQueryRequest
                {
                    Source = edit.Source,
                    FeatureIds = FeatureIdentity.FindObjectIdAttributes(edit).Select(id => id.ToString(CultureInfo.InvariantCulture)).ToArray(),
                };
                var page = await _queryClients.GetFor(edit.Source).QueryAsync(request, cancellationToken).ConfigureAwait(false);
                run.ObjectIdFields[edit.Source] = page.ObjectIdFieldName;
                return null;
            },
            cancellationToken).ConfigureAwait(false);
        return unreadable is { Outcome: UploadEvaluationOutcome.FatalFailure }
            ? unreadable with { Reason = $"{AttributeNameNeedsQuery} {unreadable.Reason}" }
            : unreadable;
    }

    // Returns why the edit must not be sent now, or null when it can be sent.
    private async Task<UploadEvaluation?> CheckServerAsync(OfflineChangeJournalEntry edit, CancellationToken cancellationToken)
    {
        if (!MustCheckServer(edit))
        {
            return null;
        }

        var knownVersions = GetKnownVersions(edit);
        if (knownVersions.Count == 0 || DeletesUnknownFeature(edit, knownVersions))
        {
            LogPushOperationUnchecked(_logger, edit.PackageId, edit.SourceId, edit.OperationId);
        }

        if (knownVersions.Count == 0)
        {
            return null;
        }

        return await ReadServerAsync(edit, () => FindServerChangeAsync(edit, knownVersions, cancellationToken), cancellationToken).ConfigureAwait(false);
    }

    private async Task<UploadEvaluation?> ReadServerAsync(
        OfflineChangeJournalEntry edit,
        Func<Task<UploadEvaluation?>> read,
        CancellationToken cancellationToken)
    {
        try
        {
            return await read().ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex) when (KeepsEditQueued(ex))
        {
            LogPushOperationRetryableException(_logger, ex, edit.PackageId, edit.SourceId, edit.OperationId);
            return UploadEvaluation.Retryable(ex);
        }
        catch (Exception ex) when (ex is HonuaException or ArgumentException)
        {
            return UploadEvaluation.Fatal(FormatException(ex));
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            LogPushOperationRetryableException(_logger, ex, edit.PackageId, edit.SourceId, edit.OperationId);
            return UploadEvaluation.Unexpected(ex);
        }
    }

    private static bool DeletesUnknownFeature(OfflineChangeJournalEntry edit, List<FeatureRecord> knownVersions)
        => edit.OperationKind == OfflineEditOperationKind.Delete
            && !FeatureIdentity.Of(edit).IsSubsetOf(knownVersions.SelectMany(version => FeatureIdentity.Of(edit, version.Id, objectId: null)));

    private static List<FeatureRecord> GetKnownVersions(OfflineChangeJournalEntry edit)
    {
        var edited = FeatureIdentity.Of(edit);
        return edit.BaseFeatures
            .Where(version => version.Id is not null && FeatureIdentity.Of(edit, version.Id, objectId: null).Overlaps(edited))
            .ToList();
    }

    private async Task<UploadEvaluation?> FindServerChangeAsync(
        OfflineChangeJournalEntry edit,
        List<FeatureRecord> knownVersions,
        CancellationToken cancellationToken)
    {
        var versionsById = knownVersions.ToLookup(version => FeatureIdentity.Of(edit, version.Id, objectId: null).Single());
        var request = new FeatureQueryRequest
        {
            Source = edit.Source,
            FeatureIds = knownVersions.Select(version => version.Id!).Distinct().ToArray(),
            IncludeGeometry = true,
        };
        var isOnServer = false;
        await foreach (var page in _queryClients.GetFor(edit.Source).QueryPagesAsync(request, cancellationToken).ConfigureAwait(false))
        {
            isOnServer |= page.Features.Count > 0;
            foreach (var current in page.Features.Where(feature => !string.IsNullOrWhiteSpace(feature.Id)))
            {
                var versions = versionsById[FeatureIdentity.Of(edit, current.Id, objectId: null).Single()].ToArray();
                var changes = FindConflictingFields(edit, versions, current);
                if (changes.Count > 0)
                {
                    return UploadEvaluation.Conflict($"The server changed {string.Join(", ", changes)} of feature '{current.Id}' since this edit was made.", null)
                        with
                    { ServerFeature = current };
                }
            }
        }

        return isOnServer || edit.OperationKind == OfflineEditOperationKind.Delete
            ? null
            : UploadEvaluation.Conflict("The feature was deleted on the server since this edit was made.", null) with { FeatureIsGone = true };
    }

    // The server never had the feature of a failed add, so an edit of it must wait for that add and not end as a conflict.
    private async Task<bool> FollowsFailedAddAsync(OfflineChangeJournalEntry edit, CancellationToken cancellationToken)
    {
        var identities = FeatureIdentity.Of(edit);
        var failed = await _changeJournal.GetFailedAsync(edit.PackageId, cancellationToken).ConfigureAwait(false);
        return failed.Any(failure =>
            failure.Edit.OperationKind == OfflineEditOperationKind.Add && FeatureIdentity.Of(failure.Edit).Overlaps(identities));
    }

    // A delete discards every value, so any value that no known version has is a conflict.
    private static IReadOnlyList<string> FindConflictingFields(
        OfflineChangeJournalEntry edit, FeatureRecord[] knownVersions, FeatureRecord current)
    {
        if (edit is { OperationKind: OfflineEditOperationKind.Update, Feature: { } edited })
        {
            return FeatureComparison.FindConflicts(knownVersions, current, edited);
        }

        return knownVersions
            .SelectMany(version => FeatureComparison.FindConflicts(
                knownVersions, current, new FeatureEditFeature { Attributes = version.Attributes, Geometry = version.Geometry }))
            .Distinct()
            .ToArray();
    }
}
