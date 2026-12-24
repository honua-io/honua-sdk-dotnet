// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using NetTopologySuite.Geometries;

namespace Honua.Sdk.Geometry.Vector.Internal;

// Turns the positions of a curve into those of a line, because the geometry model has no curves.
internal static class CurvePositions
{
    private const double RadiansPerLine = Math.PI / 90;
    private const int PositionsPerArc = 3;

    public static Coordinate[] Join(IEnumerable<Coordinate[]> parts)
    {
        var line = new List<Coordinate>();
        foreach (var part in parts.Where(static part => part.Length > 0))
        {
            if (line.Count > 0 && !line[^1].Equals2D(part[0]))
            {
                throw new FormatException($"A part of a curve starts at {part[0]}, but the part before it ends at {line[^1]}.");
            }

            line.AddRange(line.Count > 0 ? part.Skip(1) : part);
        }

        return [.. line];
    }

    // The positions are the start, a point on the arc and the end. The end is also the start of the next arc.
    public static Coordinate[] FromArcs(Coordinate[] positions)
    {
        if (positions.Length == 0)
        {
            return [];
        }

        if (positions.Length < PositionsPerArc || positions.Length % 2 == 0)
        {
            throw new FormatException($"A string of circular arcs holds {positions.Length} positions instead of an odd number of at least three.");
        }

        var line = new List<Coordinate> { positions[0] };
        for (var start = 0; start + 2 < positions.Length; start += 2)
        {
            AppendArc(line, positions.AsSpan(start, PositionsPerArc));
        }

        return [.. line];
    }

    private static void AppendArc(List<Coordinate> line, ReadOnlySpan<Coordinate> arc)
    {
        var (start, middle, end) = (arc[0], arc[1], arc[2]);
        if (FindCenter(start, middle, end) is not { } center)
        {
            line.Add(middle);
            line.Add(end);
            return;
        }

        var direction = TurnsLeft(start, middle, end) ? 1 : -1;
        AppendPart(line, middle, center, direction);
        AppendPart(line, end, center, direction);
    }

    private static void AppendPart(List<Coordinate> line, Coordinate end, Coordinate center, int direction)
    {
        var start = line[^1];
        var startAngle = AngleOf(start, center);
        var turn = direction * (AngleOf(end, center) - startAngle);
        var sweep = direction * (turn < 0 ? turn + Math.Tau : turn);

        var radius = start.Distance(center);
        var count = (int)Math.Ceiling(Math.Abs(sweep) / RadiansPerLine);
        for (var index = 1; index < count; index++)
        {
            var fraction = (double)index / count;
            var angle = startAngle + (sweep * fraction);
            var planar = new Coordinate(center.X + (radius * Math.Cos(angle)), center.Y + (radius * Math.Sin(angle)));
            line.Add(WithOrdinatesBetween(start, end, fraction, planar));
        }

        line.Add(end);
    }

    private static Coordinate WithOrdinatesBetween(Coordinate start, Coordinate end, double fraction, Coordinate planar)
    {
        var position = start.Copy();
        position.X = planar.X;
        position.Y = planar.Y;
        if (!double.IsNaN(start.Z))
        {
            position.Z = double.Lerp(start.Z, end.Z, fraction);
        }

        if (!double.IsNaN(start.M))
        {
            position.M = double.Lerp(start.M, end.M, fraction);
        }

        return position;
    }

    private static double AngleOf(Coordinate position, Coordinate center) => Math.Atan2(position.Y - center.Y, position.X - center.X);

    private static bool TurnsLeft(Coordinate start, Coordinate middle, Coordinate end) => start.Equals2D(end) || CrossProduct(start, middle, end) > 0;

    private static double CrossProduct(Coordinate start, Coordinate middle, Coordinate end)
        => ((middle.X - start.X) * (end.Y - start.Y)) - ((middle.Y - start.Y) * (end.X - start.X));

    // An arc that ends where it starts is a whole circle. Positions on one straight line have no center.
    private static Coordinate? FindCenter(Coordinate start, Coordinate middle, Coordinate end)
    {
        if (start.Equals2D(end))
        {
            return start.Equals2D(middle) ? null : new Coordinate((start.X + middle.X) / 2, (start.Y + middle.Y) / 2);
        }

        var cross = CrossProduct(start, middle, end);
        var (middleX, middleY) = (middle.X - start.X, middle.Y - start.Y);
        var (endX, endY) = (end.X - start.X, end.Y - start.Y);
        var middleSquare = (middleX * middleX) + (middleY * middleY);
        var endSquare = (endX * endX) + (endY * endY);
        var center = new Coordinate(
            start.X + (((endY * middleSquare) - (middleY * endSquare)) / (2 * cross)),
            start.Y + (((middleX * endSquare) - (endX * middleSquare)) / (2 * cross)));
        return double.IsFinite(center.X) && double.IsFinite(center.Y) ? center : null;
    }
}
