// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Net;
using Honua.Sdk.Cog.Exceptions;
using Honua.Sdk.Cog.Internal;
using Honua.Sdk.Cog.Models;
using Honua.Sdk.Cog.PmTiles;
using Honua.Sdk.Cog.PmTiles.Internal;
using Xunit;

namespace Honua.Sdk.Cog.Tests;

public sealed class CogAndPmTilesAdversarialAuditTests
{
    [Fact]
    public void CogRangeLedgerTracker_PrepareRangeOverflow_ThrowsHonuaCogException()
    {
        var tracker = new CogRangeLedgerTracker(new HonuaCogTransferLimits());

        var ex = Assert.Throws<HonuaCogException>(
            () => tracker.PrepareRange("window", long.MaxValue - 10, 20));
        Assert.Equal("invalid-range", ex.ErrorCode);
    }

    [Fact]
    public async Task CogRangeLedgerTracker_ContentRangeOverflow_ThrowsHonuaCogException()
    {
        var tracker = new CogRangeLedgerTracker(new HonuaCogTransferLimits());
        var meta = tracker.PrepareRange("metadata", 0, 16);
        using var response = new HttpResponseMessage(HttpStatusCode.PartialContent);
        response.Headers.TryAddWithoutValidation("ETag", "\"v1\"");
        response.Content.Headers.TryAddWithoutValidation("Content-Range", "bytes 0-9223372036854775807/*");

        await Assert.ThrowsAsync<HonuaCogException>(() => tracker.ValidateResponseHeadAsync(meta, response, CancellationToken.None));
    }

    [Fact]
    public async Task CogRangeLedgerTracker_DroppedValidator_ThrowsAssetChanged()
    {
        var tracker = new CogRangeLedgerTracker(new HonuaCogTransferLimits());
        var first = tracker.PrepareRange("metadata", 0, 16);
        using var resp1 = new HttpResponseMessage(HttpStatusCode.PartialContent);
        resp1.Headers.TryAddWithoutValidation("ETag", "\"v1\"");
        resp1.Content.Headers.TryAddWithoutValidation("Content-Range", "bytes 0-15/100");
        await tracker.ValidateResponseHeadAsync(first, resp1, CancellationToken.None);

        var second = tracker.PrepareRange("metadata", 16, 16);
        using var resp2 = new HttpResponseMessage(HttpStatusCode.PartialContent);
        resp2.Content.Headers.TryAddWithoutValidation("Content-Range", "bytes 16-31/100");

        var ex = await Assert.ThrowsAsync<HonuaCogException>(() => tracker.ValidateResponseHeadAsync(second, resp2, CancellationToken.None));
        Assert.Equal("asset-changed", ex.ErrorCode);
    }

    [Fact]
    public void PmTiles_DeserializeDirectory_ZeroOffsetOnFirstEntry_ThrowsInvalidData()
    {
        // 1 entry: deltaTileId=0, runLength=1, length=10, rawOffset=0
        byte[] dir = [1, 0, 1, 10, 0];

        Assert.Throws<InvalidDataException>(
            () => PmTilesBinaryCodec.DeserializeDirectory(dir, PmTilesCompression.None, 1024));
    }

    [Fact]
    public void PmTiles_FindEntry_RunLengthWrappingUlongMax_DoesNotMissMatch()
    {
        PmTilesDirectoryEntry[] entries = [new(ulong.MaxValue - 2, 0, 10, 5)];

        var found = PmTilesBinaryCodec.FindEntry(entries, ulong.MaxValue);

        Assert.NotNull(found);
    }
}
