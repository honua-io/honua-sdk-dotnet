// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Cog.Internal;
using Honua.Sdk.Cog.Models;
using Xunit;

namespace Honua.Sdk.Cog.Tests;

public sealed class CogGeoreferencingTests
{
    private const ushort ModelType = 1024;
    private const ushort GeographicCrs = 2048;
    private const ushort ProjectedCrs = 3072;
    private const ushort UserDefined = 32767;

    [Theory]
    [InlineData(null, new ushort[] { ModelType, 1, GeographicCrs, 4269, ProjectedCrs, UserDefined })]
    [InlineData(null, new ushort[] { ModelType, 1, GeographicCrs, 4269 })]
    [InlineData(null, new ushort[] { ModelType, 2, GeographicCrs, UserDefined })]
    [InlineData(null, new ushort[] { GeographicCrs, 4269, ProjectedCrs, 0 })]
    [InlineData(4978, new ushort[] { ModelType, 3, GeographicCrs, 4978 })]
    [InlineData(4978, new ushort[] { ModelType, 3, GeographicCrs, 4326 })]
    [InlineData(4978, new ushort[] { ModelType, 3, GeographicCrs, 4979 })]
    [InlineData(4936, new ushort[] { ModelType, 3, GeographicCrs, 4258 })]
    [InlineData(null, new ushort[] { ModelType, 3, GeographicCrs, 4269 })]
    [InlineData(null, new ushort[] { ModelType, 3, GeographicCrs, 0 })]
    [InlineData(4269, new ushort[] { ModelType, 2, GeographicCrs, 4269 })]
    [InlineData(4269, new ushort[] { GeographicCrs, 4269 })]
    [InlineData(32604, new ushort[] { ModelType, 1, GeographicCrs, 4326, ProjectedCrs, 32604 })]
    public void ParseIfdChain_CoordinateSystemKeys_AreReadAsOneCrs(int? srid, ushort[] keysAndValues)
    {
        var metadata = Parse(keysAndValues);

        Assert.Equal(srid, metadata.Srid);
        Assert.Equal(srid is null, metadata.HasCustomCrs);
    }

    private static CogMetadata Parse(ushort[] keysAndValues)
    {
        var entries = keysAndValues.Chunk(2).SelectMany(pair => new ushort[] { pair[0], 0, 1, pair[1] });
        var file = SyntheticCogBuilder.Build(new SyntheticCogSpec
        {
            GeoKeys = [1, 1, 0, (ushort)(keysAndValues.Length / 2), .. entries],
        });
        return CogTiffParser.ParseIfdChain(file, file.Length, etag: null);
    }
}
