// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Abstractions.Features;

namespace Honua.Sdk.Grpc;

public sealed partial class HonuaGrpcClient
{
    private const int ServerMaximumIdCount = 2000;

    private static FeatureQueryRequest[] SplitLongIdList(FeatureQueryRequest request)
        => ResolveObjectIds(request) is { Count: > ServerMaximumIdCount } ids
            ? LongIdList.Split(ids.Order(), new IdListLimit(ServerMaximumIdCount))
                .Select(part => request with { Ids = part, FeatureIds = null })
                .ToArray()
            : [request];

    private async Task<FeatureQueryResult> SummarizeAsync(
        FeatureQueryRequest[] parts, CancellationToken cancellationToken)
    {
        LongIdList.EnsureCanSplit(parts[0] with { OrderBy = null });
        var total = new FeatureQueryResult { ProviderName = ProviderName };
        foreach (var part in parts)
        {
            var summary = await QueryPageAsync(part, cancellationToken).ConfigureAwait(false);
            total = summary with
            {
                NumberMatched = summary.NumberMatched is { } count ? count + (total.NumberMatched ?? 0) : total.NumberMatched,
                Extent = Union(total.Extent, summary.Extent),
                Crs = summary.Crs ?? total.Crs,
            };
        }

        return total;
    }

    private static FeatureBoundingBox? Union(FeatureBoundingBox? first, FeatureBoundingBox? second)
        => first is null || second is null
            ? first ?? second
            : second with
            {
                MinX = Math.Min(first.MinX, second.MinX),
                MinY = Math.Min(first.MinY, second.MinY),
                MaxX = Math.Max(first.MaxX, second.MaxX),
                MaxY = Math.Max(first.MaxY, second.MaxY),
            };
}
