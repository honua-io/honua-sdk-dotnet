// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Cog.Exceptions;
using Honua.Sdk.Cog.Models;

namespace Honua.Sdk.Cog.Internal;

internal sealed record CogMaskLevel
{
    private const int MostSignificantBitFirst = 1;

    public required CogOverviewLevel Layout { get; init; }

    public required string Compression { get; init; }

    public required int BitsPerSample { get; init; }

    public required int FillOrder { get; init; }

    public required int Predictor { get; init; }

    internal long TileBytes => (long)RowBytes * Layout.TileHeight;

    private int RowBytes => checked((Layout.TileWidth * BitsPerSample) + 7) / 8;

    internal void RequireSupported()
    {
        if (Layout.TileWidth <= 0 || Layout.TileHeight <= 0 || BitsPerSample is not (1 or 8) ||
            FillOrder != MostSignificantBitFirst || Predictor != 1)
        {
            throw new HonuaCogException(
                "unsupported-format",
                "Direct client-side COG decoding supports internal masks that are tiled and hold 1 or 8 bits per pixel without a predictor.");
        }
    }

    internal bool IsValid(byte[] tile, int column, int row)
    {
        var rowStart = row * RowBytes;
        return BitsPerSample == 8
            ? tile[rowStart + column] != 0
            : (tile[rowStart + (column >> 3)] & (0x80 >> (column & 7))) != 0;
    }
}
