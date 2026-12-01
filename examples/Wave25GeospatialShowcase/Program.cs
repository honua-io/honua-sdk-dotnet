// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Wave25GeospatialShowcase;

var summary = await Wave25GeospatialDemo.RunAsync(Console.Out);

var ok =
    summary.BranchPostedChanges == 4 &&
    summary.CloudNativeFeaturesDecoded == 2 &&
    summary.TerrainMaxHeightMeters > 4000f &&
    summary.LegacyGisTileBytes > 0 &&
    summary.H3TotalCellCount == 2 &&
    summary.StreamBufferedAccepted == 2;

return ok ? 0 : 1;
