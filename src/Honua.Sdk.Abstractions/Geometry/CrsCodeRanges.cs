// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

namespace Honua.Sdk.Geometry;

internal static class CrsCodeRanges
{
    public static bool Contains((int First, int Last)[] sortedRanges, int code)
    {
        var low = 0;
        var high = sortedRanges.Length - 1;
        while (low <= high)
        {
            var middle = (low + high) / 2;
            var (first, last) = sortedRanges[middle];
            if (code < first)
            {
                high = middle - 1;
            }
            else if (code > last)
            {
                low = middle + 1;
            }
            else
            {
                return true;
            }
        }

        return false;
    }
}
