// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

namespace Honua.Sdk.Abstractions.Features;

internal static class EmptySelection
{
    public const string SqlWhere = "1=0";

    public static bool SelectsNoRows(this FeatureQueryBase query)
        => IsEmpty(query.Ids, query.FeatureIds);

    public static bool IsEmpty<TFirst, TSecond>(IReadOnlyList<TFirst>? firstIds, IReadOnlyList<TSecond>? secondIds)
        => (firstIds is not null || secondIds is not null)
            && firstIds is not { Count: > 0 }
            && secondIds is not { Count: > 0 };
}
