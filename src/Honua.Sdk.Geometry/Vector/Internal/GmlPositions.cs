// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Globalization;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using NetTopologySuite.Geometries;

namespace Honua.Sdk.Geometry.Vector.Internal;

internal static class GmlPositions
{
    public static Coordinate[] Read(XElement geometry) => [.. GmlGeometryBuilder.KnownChildrenOf(geometry, IsPositions).SelectMany(ReadChild)];

    public static string[] SplitValues(XElement element) => SplitAtWhitespace(element.Value);

    private static bool IsPositions(string name)
        => name is "pos" or "posList" or "coordinates" or "coord" or "pointProperty" or "pointRep";

    private static IEnumerable<Coordinate> ReadChild(XElement child) => child.Name.LocalName switch
    {
        "pos" => [ReadPosition(child)],
        "posList" => ReadList(child),
        "coordinates" => ReadTuples(child),
        "coord" => [ReadParts(child)],
        _ => GmlGeometryBuilder.ContentOf(child).SelectMany(Read),
    };

    private static Coordinate ReadPosition(XElement position)
        => SplitValues(position) is { Length: 2 or 3 } values
            ? ToCoordinate(values)
            : throw new FormatException($"GML position '{position.Value.Trim()}' does not hold two or three values.");

    private static Coordinate ReadParts(XElement coord)
    {
        var values = coord.Elements().Where(part => part.Name.LocalName is "X" or "Y" or "Z").Select(static part => part.Value).ToArray();
        return values.Length is 2 or 3
            ? ToCoordinate(values)
            : throw new FormatException($"A GML coord holds {values.Length} values instead of two or three.");
    }

    private static IEnumerable<Coordinate> ReadList(XElement positions)
    {
        var values = SplitValues(positions);
        return values.Chunk(ResolveListDimension(positions, values.Length)).Select(ToCoordinate);
    }

    private static int ResolveListDimension(XElement positions, int count)
    {
        var dimension = DeclaredDimension(positions) ?? DimensionFromPositionCount(positions, count) ?? ImpliedDimension(positions);
        return dimension is 2 or 3 && count % dimension == 0
            ? dimension
            : throw new FormatException(
                $"A GML posList holds {count} values, which does not match {dimension} values for each position.");
    }

    private static int? DimensionFromPositionCount(XElement positions, int valueCount)
        => int.TryParse(positions.Attribute("count")?.Value, NumberStyles.None, CultureInfo.InvariantCulture, out var positionCount) &&
           positionCount > 0 && valueCount % positionCount == 0
            ? valueCount / positionCount
            : null;

    // A list that states no dimension has the dimension of its CRS. Some files name a horizontal CRS for positions
    // with a height, which shows in the count of values or in a ring that closes only in three dimensions.
    private static int ImpliedDimension(XElement positions)
    {
        var values = SplitValues(positions);
        var showsHeights = values.Length % 2 != 0 || HasThreeDimensionalCrs(positions) || ClosesOnlyWithHeights(positions, values);
        return values.Length % 3 == 0 && showsHeights ? 3 : 2;
    }

    private static bool HasThreeDimensionalCrs(XElement positions)
        => CrsName.TryParse(GmlGeometryElements.InheritedName(positions), out var name) &&
           (name.Reference.VcsWkid is not null ||
            (name.Reference.EpsgOrEsriCode is { } code && ThreeDimensionalCrsCodes.Contains(code)));

    private static bool ClosesOnlyWithHeights(XElement positions, string[] values)
        => positions.Parent?.Name.LocalName == "LinearRing" && !Closes(values, 2) && Closes(values, 3);

    private static bool Closes(string[] values, int dimension)
        => values.Length > dimension && values.AsSpan(0, dimension).SequenceEqual(values.AsSpan(values.Length - dimension));

    private static int? DeclaredDimension(XElement element)
    {
        var raw = element.AncestorsAndSelf()
            .Select(candidate => candidate.Attribute("srsDimension")?.Value)
            .FirstOrDefault(value => value is not null);
        if (raw is null)
        {
            return null;
        }

        return int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out var dimension)
            ? dimension
            : throw new FormatException($"GML srsDimension '{raw}' is not a valid integer.");
    }

    // GML 2 lets the element choose its separators: "1,2 3,4" by default.
    private static IEnumerable<Coordinate> ReadTuples(XElement coordinates)
    {
        var tupleSeparator = Separator(coordinates, "ts", " ");
        var valueSeparator = Separator(coordinates, "cs", ",");
        var decimalSeparator = Separator(coordinates, "decimal", ".");
        var text = string.IsNullOrWhiteSpace(valueSeparator)
            ? coordinates.Value
            : Regex.Replace(coordinates.Value, $@"\s*{Regex.Escape(valueSeparator)}\s*", _ => valueSeparator);
        var tuples = string.IsNullOrWhiteSpace(tupleSeparator)
            ? SplitAtWhitespace(text)
            : text.Split(tupleSeparator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return tuples.Select(tuple =>
        {
            var values = string.IsNullOrWhiteSpace(valueSeparator)
                ? SplitAtWhitespace(tuple)
                : tuple.Split(valueSeparator, StringSplitOptions.TrimEntries);
            return values.Length is 2 or 3
                ? ToCoordinate(Array.ConvertAll(values, value => value.Replace(decimalSeparator, ".", StringComparison.Ordinal)))
                : throw new FormatException($"GML coordinate '{tuple}' does not hold two or three values.");
        });
    }

    private static string Separator(XElement coordinates, string name, string standard)
        => coordinates.Attribute(name)?.Value is { Length: > 0 } declared ? declared : standard;

    private static string[] SplitAtWhitespace(string text) => text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);

    private static Coordinate ToCoordinate(string[] values)
        => values.Length == 3
            ? new CoordinateZ(Parse(values[0]), Parse(values[1]), Parse(values[2]))
            : new Coordinate(Parse(values[0]), Parse(values[1]));

    private static double Parse(string value)
    {
        var parsed = double.Parse(value, NumberStyles.Float, CultureInfo.InvariantCulture);
        return double.IsFinite(parsed)
            ? parsed
            : throw new FormatException($"GML coordinate value '{value}' is not a finite number.");
    }
}
