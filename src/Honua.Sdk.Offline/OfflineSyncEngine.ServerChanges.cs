// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Abstractions;
using Honua.Sdk.Abstractions.Features;
using Honua.Sdk.Offline.Abstractions;

namespace Honua.Sdk.Offline;

public sealed partial class OfflineSyncEngine
{
    private bool MustCheckServer(OfflineChangeJournalEntry edit)
        => edit.OperationKind != OfflineEditOperationKind.Add
            && _options.ConflictStrategy != OfflineConflictStrategy.ClientWins;

    /// <returns>Why the edit must not be sent now, or null when it can be sent.</returns>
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

        try
        {
            return await FindServerChangeAsync(edit, knownVersions, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex) when (IsRetryableSyncException(ex))
        {
            LogPushOperationRetryableException(_logger, ex, edit.PackageId, edit.SourceId, edit.OperationId);
            return UploadEvaluation.Retryable(FormatException(ex), null);
        }
        catch (HonuaException ex)
        {
            return UploadEvaluation.Fatal(FormatException(ex));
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
        await foreach (var page in _queryClients.GetFor(edit.Source).QueryPagesAsync(request, cancellationToken).ConfigureAwait(false))
        {
            foreach (var current in page.Features.Where(feature => !string.IsNullOrWhiteSpace(feature.Id)))
            {
                var versions = versionsById[FeatureIdentity.Of(edit, current.Id, objectId: null).Single()].ToArray();
                var changes = FindConflictingFields(edit, versions, current);
                if (changes.Count > 0)
                {
                    return UploadEvaluation.Conflict($"The server changed {string.Join(", ", changes)} of feature '{current.Id}' since this edit was made.", null)
                        with { ServerFeature = current };
                }
            }
        }

        return null;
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
