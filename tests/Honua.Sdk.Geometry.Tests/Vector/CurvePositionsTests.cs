// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Geometry.Vector.Internal;
using NetTopologySuite.Geometries;

namespace Honua.Sdk.Geometry.Tests.Vector;

public sealed class CurvePositionsTests
{
    // Three points of a circle around (10, 20) with the radius 5, by their angles in degrees.
    [Theory]
    [InlineData(0, 90, 180, 180)]
    [InlineData(180, 90, 0, -180)]
    [InlineData(170, 180, 190, 20)]
    [InlineData(10, 0, -10, -20)]
    [InlineData(0, 10, 350, 350)]
    [InlineData(0, 300, 10, -350)]
    [InlineData(0, 180, 0, 360)]
    public void FromArcs_FollowsTheCircleThroughTheMiddlePosition(double start, double middle, double end, double sweep)
    {
        var line = CurvePositions.FromArcs([OnCircle(start), OnCircle(middle), OnCircle(end)]);

        Assert.All(line, position => Assert.Equal(5, position.Distance(new Coordinate(10, 20)), 9));
        Assert.Equal(OnCircle(end), line[^1]);
        Assert.Equal(Math.Abs(sweep) * Math.PI / 180 * 5, new LineString(line).Length, 0.01);
        var quarter = OnCircle(start + (sweep / 4));
        Assert.True(new LineString(line).Distance(new Point(quarter)) < 0.01, $"The line misses {quarter}.");
    }

    [Fact]
    public void FromArcs_InterpolatesHeightsAndMeasures()
    {
        var line = CurvePositions.FromArcs([new CoordinateZM(5, 0, 0, 100), new CoordinateZM(0, 5, 10, 200), new CoordinateZM(-5, 0, 30, 300)]);

        int[] samples = [0, 9, 45, 54, 90];
        Assert.Equal(
            [(0.0, 100.0), (2, 120), (10, 200), (14, 220), (30, 300)],
            samples.Select(index => (Math.Round(line[index].Z, 9), Math.Round(line[index].M, 9))));
    }

    [Fact]
    public void FromArcs_PositionsOnOneLine_StayStraight()
        => Assert.Equal([new(0, 0), new(1, 1), new(4, 4)], CurvePositions.FromArcs([new(0, 0), new(1, 1), new(4, 4)]));

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(4)]
    public void FromArcs_WrongNumberOfPositions_IsRefused(int count)
        => Assert.Throws<FormatException>(() => CurvePositions.FromArcs([.. Enumerable.Range(0, count).Select(x => new Coordinate(x, (double)x * x))]));

    private static Coordinate OnCircle(double degrees)
    {
        var (sine, cosine) = Math.SinCos(double.DegreesToRadians(degrees));
        return new Coordinate(10 + (5 * cosine), 20 + (5 * sine));
    }
}
