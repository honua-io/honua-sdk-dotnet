// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Globalization;
using System.Xml.Linq;
using Honua.Sdk.OgcFeatures.Internal;
using Honua.Sdk.OgcFeatures.Wfs.Models;

namespace Honua.Sdk.OgcFeatures.Wfs.Parsing;

internal static class WfsTransactionResponseParser
{
    public static WfsTransactionResponse Parse(string xml)
    {
        var root = OgcClassicClientHelpers.ParseXmlRoot(xml, "WFS TransactionResponse");
        if (!string.Equals(root.Name.LocalName, "TransactionResponse", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidDataException($"Expected WFS TransactionResponse root element, got '{root.Name.LocalName}'.");
        }

        var summary = OgcClassicClientHelpers.FindChild(root, "TransactionSummary");
        var inserted = ReadNullableIntChild(summary, "totalInserted");
        var updated = ReadNullableIntChild(summary, "totalUpdated");
        var replaced = ReadNullableIntChild(summary, "totalReplaced");
        var deleted = ReadNullableIntChild(summary, "totalDeleted");
        return new WfsTransactionResponse
        {
            TotalInserted = inserted ?? 0,
            TotalUpdated = updated ?? 0,
            TotalReplaced = replaced ?? 0,
            TotalDeleted = deleted ?? 0,
            ReportedInserted = inserted,
            ReportedUpdatedOrReplaced = updated.HasValue || replaced.HasValue
                ? (int)Math.Clamp((long)(updated ?? 0) + (replaced ?? 0), int.MinValue, int.MaxValue)
                : null,
            ReportedDeleted = deleted,
            InsertedFeatures = ParseFeatureResults(OgcClassicClientHelpers.FindChild(root, "InsertResults")),
            ReplacedFeatures = ParseFeatureResults(OgcClassicClientHelpers.FindChild(root, "ReplaceResults")),
            OperationResults = ParseOperationReceipts(OgcClassicClientHelpers.FindChild(root, "OperationResults")),
        };
    }

    private static int? ReadNullableIntChild(XElement? parent, string localName)
    {
        var raw = OgcClassicClientHelpers.FindChildValue(parent, localName);
        return int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out var value) ? value : null;
    }

    private static List<WfsTransactionFeatureResult> ParseFeatureResults(XElement? container)
    {
        if (container is null)
        {
            return [];
        }

        var results = new List<WfsTransactionFeatureResult>();
        foreach (var featureElement in container.Elements().Where(static e => e.Name.LocalName == "Feature"))
        {
            var handle = featureElement.Attribute("handle")?.Value;
            var resourceId = ReadResourceId(featureElement);
            if (!string.IsNullOrEmpty(resourceId))
            {
                results.Add(new WfsTransactionFeatureResult { ResourceId = resourceId, Handle = handle });
            }
        }

        return results;
    }

    private static List<WfsTransactionOperationReceipt> ParseOperationReceipts(XElement? container)
    {
        if (container is null)
        {
            return [];
        }

        var receipts = new List<WfsTransactionOperationReceipt>();
        foreach (var item in container.Elements().Where(static e => e.Name.LocalName == "OperationResult"))
        {
            var seqRaw = item.Attribute("sequence")?.Value;
            _ = int.TryParse(seqRaw, NumberStyles.Integer, CultureInfo.InvariantCulture, out var sequence);
            receipts.Add(new WfsTransactionOperationReceipt
            {
                Sequence = sequence,
                Action = item.Attribute("action")?.Value ?? string.Empty,
                CommitState = ParseCommitState(item.Attribute("committed")?.Value),
                Handle = item.Attribute("handle")?.Value,
                ResourceId = ReadResourceId(item),
                ErrorMessage = OgcClassicClientHelpers.FindChildValue(item, "Error"),
            });
        }

        return receipts;
    }

    private static WfsTransactionCommitState ParseCommitState(string? raw)
    {
        if (string.Equals(raw, "true", StringComparison.OrdinalIgnoreCase))
        {
            return WfsTransactionCommitState.Committed;
        }

        return string.Equals(raw, "false", StringComparison.OrdinalIgnoreCase)
            ? WfsTransactionCommitState.Rejected
            : WfsTransactionCommitState.Unknown;
    }

    private static string? ReadResourceId(XElement element)
    {
        var ridElement = OgcClassicClientHelpers.FindChild(element, "ResourceId");
        var rid = ridElement?.Attribute("rid")?.Value;
        if (!string.IsNullOrWhiteSpace(rid))
        {
            return rid;
        }

        var fidElement = OgcClassicClientHelpers.FindChild(element, "FeatureId");
        return fidElement?.Attribute("fid")?.Value;
    }
}
