// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

namespace Wave25GeospatialShowcase;

public sealed record Wave25ShowcaseSummary(
    int BranchPostedChanges,
    int CloudNativeFeaturesDecoded,
    float TerrainMaxHeightMeters,
    int VectorTileBytes,
    int LegacyGisTileBytes,
    string PrintOutputPath,
    int H3TotalCellCount,
    int StreamBufferedAccepted);

public static class Wave25GeospatialDemo
{
    public static async Task<Wave25ShowcaseSummary> RunAsync(
        TextWriter output,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(output);

        await output.WriteLineAsync("Honua .NET SDK Wave 2 / 2.5 Geospatial Showcase (in-process mocks)", cancellationToken);
        await output.WriteLineAsync(string.Empty, cancellationToken);

        var branchPosted = await BranchVersioningSection.RunAsync(output, cancellationToken);
        var cloudFeatures = await CloudNativeSection.RunAsync(output, cancellationToken);
        var (maxHeight, vectorTileBytes) = await TerrainAndTilesSection.RunAsync(output, cancellationToken);
        var legacyTileBytes = await LegacyGisSection.RunAsync(output, cancellationToken);
        var (printUrl, h3Cells, streamAccepted) = await PrintingTemporalH3StreamSection.RunAsync(output, cancellationToken);

        return new Wave25ShowcaseSummary(
            branchPosted,
            cloudFeatures,
            maxHeight,
            vectorTileBytes,
            legacyTileBytes,
            printUrl,
            h3Cells,
            streamAccepted);
    }
}
