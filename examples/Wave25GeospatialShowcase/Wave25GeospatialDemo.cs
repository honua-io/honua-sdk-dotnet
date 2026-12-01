// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

namespace Wave25GeospatialShowcase;

public sealed record Wave25ShowcaseSummary
{
    public required int BranchPostedChanges { get; init; }
    public required int CloudNativeFeaturesDecoded { get; init; }
    public required float TerrainMaxHeightMeters { get; init; }
    public required int VectorTileBytes { get; init; }
    public required int LegacyGisTileBytes { get; init; }
    public required string PrintOutputPath { get; init; }
    public required int H3TotalCellCount { get; init; }
    public required int StreamBufferedAccepted { get; init; }
}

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

        return new Wave25ShowcaseSummary
        {
            BranchPostedChanges = branchPosted,
            CloudNativeFeaturesDecoded = cloudFeatures,
            TerrainMaxHeightMeters = maxHeight,
            VectorTileBytes = vectorTileBytes,
            LegacyGisTileBytes = legacyTileBytes,
            PrintOutputPath = printUrl,
            H3TotalCellCount = h3Cells,
            StreamBufferedAccepted = streamAccepted,
        };
    }
}
