// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Runtime.CompilerServices;

namespace Honua.Sdk.Abstractions.Features;

// Servers limit how many ids one request may name, so a longer list is read in parts.
internal static class LongIdList
{
    public static IReadOnlyList<IReadOnlyList<T>> Split<T>(IEnumerable<T> ids, IdListLimit limit)
    {
        var parts = new List<IReadOnlyList<T>>();
        var part = new List<T>();
        var length = 0;
        foreach (var id in ids.Distinct())
        {
            var idLength = IdListLimit.LengthOf(id!.ToString()!);
            if (part.Count > 0 && (part.Count == limit.Count || length + idLength > limit.Length))
            {
                parts.Add(part);
                part = [];
                length = 0;
            }

            part.Add(id);
            length += idLength;
        }

        parts.Add(part);
        return parts;
    }

    private static void EnsureCanSplit(FeatureQueryRequest request)
    {
        if (!string.IsNullOrWhiteSpace(request.OrderBy) || request.ReturnDistinct is true)
        {
            throw new NotSupportedException(
                "This id list is too long for one request, and rows that arrive in several answers have no common order " +
                "and may repeat values. Leave out OrderBy and ReturnDistinct, or select fewer ids.");
        }
    }

    public static async IAsyncEnumerable<FeatureQueryResult> ReadPartsAsync(
        FeatureQueryRequest request,
        IReadOnlyList<FeatureQueryRequest> parts,
        Func<FeatureQueryRequest, CancellationToken, IAsyncEnumerable<FeatureQueryResult>> readPages,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        EnsureCanSplit(request);
        var rowsToSkip = request.Offset ?? 0;
        for (var index = 0; index < parts.Count; index++)
        {
            var part = parts[index] with { Offset = null, Limit = null, MaxPages = null };
            await foreach (var page in readPages(part, cancellationToken).ConfigureAwait(false))
            {
                var rows = Math.Max(page.Features.Count, page.ObjectIds.Count);
                if (rows > rowsToSkip)
                {
                    yield return SkipRows(page, rowsToSkip) with
                    {
                        NumberMatched = null,
                        HasMoreResults = page.HasMoreResults || index < parts.Count - 1,
                    };
                }

                rowsToSkip = Math.Max(0, rowsToSkip - rows);
            }
        }
    }

    private static FeatureQueryResult SkipRows(FeatureQueryResult page, int count)
    {
        if (count == 0)
        {
            return page;
        }

        var features = page.Features.Skip(count).ToArray();
        return page with { Features = features, ObjectIds = page.ObjectIds.Skip(count).ToArray(), NumberReturned = features.Length };
    }
}

internal sealed record IdListLimit(int Count, int Length = int.MaxValue)
{
    private const int EscapedSeparatorLength = 3;

    // Many servers and proxies refuse a request line above 8,192 characters.
    private const int MaximumAddressLength = 8000;

    public static IdListLimit ForAddress(int count, int addressLengthWithoutIds)
        => new(count, Math.Max(1, MaximumAddressLength - addressLengthWithoutIds));

    public static int LengthOf(string id) => Uri.EscapeDataString(id).Length + EscapedSeparatorLength;
}
