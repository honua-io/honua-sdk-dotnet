// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Abstractions.Features;
using Honua.Sdk.OgcFeatures.Wfs.Models;

namespace Honua.Sdk.OgcFeatures.Wfs;

public sealed partial class HonuaWfsClient
{
    private readonly record struct RequestedEdit(string Action, string? Id, string? TypeName);

    private readonly record struct TargetedEditGroup(
        string Action,
        string? TypeName,
        List<string> TargetIds,
        int? CommittedCount)
    {
        public required long?[] ObjectIds { get; init; }
    }

    private FeatureEditResponse MapTransactionToFeatureEditResponse(
        WfsTransactionResponse response,
        FeatureEditRequest request,
        SharedEditPlan plan)
    {
        var receipts = response.OperationResults
            .Where(static receipt => !string.IsNullOrEmpty(receipt.Handle))
            .ToLookup(static receipt => receipt.Handle!, StringComparer.Ordinal);
        var updates = new TargetedEditGroup("Update", request.Source.TypeName, plan.UpdateIds, response.ReportedUpdatedOrReplaced)
        {
            ObjectIds = request.Updates.Zip(
                plan.UpdateIds, (update, id) => update.ObjectId ?? WfsResourceId.ReadObjectId(id, request.Source.TypeName)).ToArray(),
        };
        var deletes = new TargetedEditGroup("Delete", request.Source.TypeName, plan.DeleteIds, response.ReportedDeleted)
        {
            // The request serializes string IDs first, then numeric IDs as type-qualified resource IDs.
            ObjectIds = [.. request.DeleteIds.Select(id => WfsResourceId.ReadObjectId(id, request.Source.TypeName)), .. request.DeleteObjectIds],
        };

        return new FeatureEditResponse
        {
            ProviderName = ProviderName,
            AddResults = MapAddResults(response, request.Adds.Count, receipts),
            UpdateResults = MapTargetedResults(updates, receipts),
            DeleteResults = MapTargetedResults(deletes, receipts),
        };
    }

    private static List<FeatureEditResult> MapAddResults(
        WfsTransactionResponse response,
        int addCount,
        ILookup<string, WfsTransactionOperationReceipt> receipts)
    {
        var results = new List<FeatureEditResult>(addCount);
        var features = response.InsertedFeatures.ToLookup(feature => feature.Handle, StringComparer.Ordinal);
        var positional = response.InsertedFeatures.Count == addCount &&
            response.InsertedFeatures.All(feature => string.IsNullOrEmpty(feature.Handle));
        string? unconfirmed = null;
        for (var i = 0; i < addCount; i++)
        {
            var handle = $"add-{i}";
            var matches = features[handle];
            if (matches.Count() > 1)
            {
                results.Add(UnknownCommit(null, $"WFS-T returned multiple inserted features for {handle}."));
                continue;
            }

            var id = positional ? response.InsertedFeatures[i].ResourceId : matches.SingleOrDefault()?.ResourceId;
            var receipt = MapOperationReceipt(receipts[handle], new RequestedEdit("Insert", id, TypeName: null));
            if (receipt is not null)
            {
                results.Add(receipt);
            }
            else if (response.ReportedInserted == addCount || id is not null && response.ReportedInserted is null or > 0)
            {
                results.Add(new FeatureEditResult { Id = id, Succeeded = true });
            }
            else
            {
                results.Add(UnknownCommit(id, unconfirmed ??= DescribeUnconfirmedInserts(response)));
            }
        }

        return results;
    }

    private static string DescribeUnconfirmedInserts(WfsTransactionResponse response)
    {
        const string reason = "WFS-T did not confirm the requested inserts.";
        var unattributed = response.InsertedFeatures
            .Where(feature => string.IsNullOrEmpty(feature.Handle))
            .Select(feature => feature.ResourceId);
        var ids = string.Join(", ", unattributed);
        return ids.Length == 0 ? reason : $"{reason} Unattributed server IDs: {ids}.";
    }

    private static List<FeatureEditResult> MapTargetedResults(
        TargetedEditGroup group,
        ILookup<string, WfsTransactionOperationReceipt> receipts)
    {
        var results = new List<FeatureEditResult>(group.TargetIds.Count);
        var prefix = group.Action == "Update" ? "update-" : "delete-";
        for (var i = 0; i < group.TargetIds.Count; i++)
        {
            var id = group.TargetIds[i];
            var receipt = MapOperationReceipt(receipts[$"{prefix}{i}"], new RequestedEdit(group.Action, id, group.TypeName));
            var result = receipt ?? (group.CommittedCount == group.TargetIds.Count
                ? new FeatureEditResult { Id = id, Succeeded = true }
                : UnknownCommit(id, $"WFS-T did not confirm the requested {group.Action} operations."));
            results.Add(result with { ObjectId = group.ObjectIds[i] });
        }

        return results;
    }

    private static FeatureEditResult? MapOperationReceipt(
        IEnumerable<WfsTransactionOperationReceipt> matches, RequestedEdit edit)
    {
        var id = edit.Id;
        using var enumerator = matches.GetEnumerator();
        if (!enumerator.MoveNext())
        {
            return null;
        }

        var receipt = enumerator.Current;
        if (enumerator.MoveNext())
        {
            return UnknownCommit(id, "WFS-T returned multiple receipts for the same operation handle.");
        }

        if ((!string.IsNullOrEmpty(receipt.Action) && !string.Equals(receipt.Action, edit.Action, StringComparison.OrdinalIgnoreCase)) ||
            (receipt.ResourceId is not null && !NamesSameFeature(receipt.ResourceId, edit)))
        {
            return UnknownCommit(id, "WFS-T returned a receipt for a different operation.");
        }

        var succeeded = receipt.CommitState == WfsTransactionCommitState.Committed;
        return new FeatureEditResult
        {
            Id = receipt.ResourceId ?? id,
            Succeeded = succeeded,
            Error = succeeded ? null : new FeatureEditError
            {
                CommitUnknown = receipt.CommitState == WfsTransactionCommitState.Unknown,
                Message = receipt.ErrorMessage ?? "WFS-T operation failed.",
            },
        };
    }

    private static bool NamesSameFeature(string receiptId, RequestedEdit edit)
        => edit.Id is null || receiptId == edit.Id ||
            WfsResourceId.RemoveTypePrefix(receiptId, edit.TypeName) == WfsResourceId.RemoveTypePrefix(edit.Id, edit.TypeName);

    private static FeatureEditResult UnknownCommit(string? id, string reason) => new()
    {
        Id = id,
        Error = new FeatureEditError { Message = reason, CommitUnknown = true },
    };
}
