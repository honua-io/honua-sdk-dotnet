// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Abstractions.Http;

namespace Honua.Sdk.Abstractions.Tests.Http;

public sealed class OgcBboxTests
{
    [Fact]
    public void Format_Validates6Element3DBboxAndAllowsAntimeridianCrossing()
    {
        Assert.Equal("-120,30,0,-110,40,500", OgcBbox.Format([-120, 30, 0, -110, 40, 500]));
        Assert.Equal("170,-10,-170,10", OgcBbox.Format([170, -10, -170, 10]));
        Assert.Equal("170,-10,0,-170,10,500", OgcBbox.Format([170, -10, 0, -170, 10, 500]));

        Assert.Throws<ArgumentException>(() => OgcBbox.Format([-120, 30, 500, -110, 40, 100]));
        Assert.Throws<ArgumentException>(() => OgcBbox.Format([-120, 40, 0, -110, 30, 100]));
        Assert.Throws<ArgumentException>(() => OgcBbox.Format([500000, 0, 100000, 10000]));
        Assert.Throws<ArgumentException>(() => OgcBbox.Format([-120, 30, 0, -110, 40]));
    }
}
