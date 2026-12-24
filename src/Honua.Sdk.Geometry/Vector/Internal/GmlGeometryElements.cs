// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Globalization;
using System.Xml.Linq;
using NetTopologySuite;
using NetTopologySuite.Geometries;
using NtsGeometry = NetTopologySuite.Geometries.Geometry;

namespace Honua.Sdk.Geometry.Vector.Internal;

internal static class GmlGeometryElements
{
    private static readonly GeometryFactory DefaultGeometryFactory =
        NtsGeometryServices.Instance.CreateGeometryFactory();

    private static readonly HashSet<string> GeometryNames =
    [
        "Point", "MultiPoint",
        "LineString", "LinearRing", "Ring", "Curve", "CompositeCurve", "OrientableCurve", "MultiLineString", "MultiCurve",
        "Polygon", "Surface", "Shell", "CompositeSurface", "OrientableSurface", "PolyhedralSurface", "TriangulatedSurface", "Tin",
        "MultiPolygon", "MultiSurface",
        "Solid", "CompositeSolid", "MultiSolid",
        "MultiGeometry", "GeometryCollection", "GeometricComplex",
        "Envelope",
    ];

    public static bool IsGeometry(XElement element) => GmlNamespaces.IsGml(element) && GeometryNames.Contains(element.Name.LocalName);

    public static NtsGeometry Read(XElement element, GeometryFactory? geometryFactory)
    {
        var crs = ReadCrs(element);
        var factory = geometryFactory ?? DefaultGeometryFactory;
        var geometry = IsEnvelope(element)
            ? factory.ToGeometry(ReadEnvelope(element, crs) ?? throw new NotSupportedException(
                "A GML element 'Envelope' needs a lowerCorner and an upperCorner east of it. Only a CRS of the whole world can cross the antimeridian."))
            : ReadCoordinates(element, crs, factory);
        if (crs?.Reference.EpsgOrEsriCode is { } srid)
        {
            geometry.SRID = srid;
        }

        return geometry;
    }

    public static Envelope? ReadExtent(XElement root)
    {
        var element = root.Elements().Where(static child => child.Name.LocalName == "boundedBy").Elements().FirstOrDefault(IsEnvelope);
        return element is null ? null : ReadEnvelope(element, ReadCrs(element));
    }

    // The name nearest to the positions applies. Positions under no name take the one that the geometry's
    // bounds, the feature or the collection declares, then the one of another part.
    public static string? ReadSrsName(XElement element)
    {
        var fallback = new Lazy<string?>(() => InheritedName(element) ?? FirstDeclaredName(element));
        var names = element.DescendantsAndSelf()
            .Where(descendant => HoldsPositions(descendant) && !IsInBounds(descendant, element))
            .Select(positions => NearestName(positions, element) ?? fallback.Value)
            .Distinct(StringComparer.Ordinal)
            .ToList();
        if (names is not [{ } first, .. var others])
        {
            return fallback.Value;
        }

        RequireSameCoordinates(first, others);
        return first;
    }

    private static CrsName? ReadCrs(XElement element)
        => ReadSrsName(element) is { } srsName ? CrsName.Parse(srsName) : null;

    public static bool HoldsPositions(XElement element)
        => GmlNamespaces.IsGml(element) && element.Name.LocalName is
            "pos" or "posList" or "coordinates" or "coord" or "lowerCorner" or "upperCorner";

    private static bool IsInBounds(XElement positions, XElement geometry)
        => WithinGeometry(positions, geometry).Any(ancestor => GmlNamespaces.IsGml(ancestor) && ancestor.Name.LocalName == "boundedBy");

    private static IEnumerable<XElement> WithinGeometry(XElement positions, XElement geometry)
        => positions.AncestorsAndSelf().TakeWhile(ancestor => ancestor != geometry.Parent);

    private static string? NearestName(XElement positions, XElement geometry)
        => WithinGeometry(positions, geometry)
            .Select(SrsNameAttribute)
            .FirstOrDefault(name => name is not null);

    private static string? FirstDeclaredName(XElement geometry)
        => geometry.DescendantsAndSelf().Select(SrsNameAttribute).FirstOrDefault(name => name is not null);

    public static string? InheritedName(XElement geometry)
        => geometry.AncestorsAndSelf()
            .Select(ancestor => SrsNameAttribute(ancestor) ?? BoundingEnvelopeSrsName(ancestor))
            .FirstOrDefault(name => name is not null);

    private static void RequireSameCoordinates(string first, IEnumerable<string?> others)
    {
        var expected = CrsName.Parse(first);
        foreach (var other in others.OfType<string>())
        {
            var actual = CrsName.Parse(other);
            if (!actual.Reference.IsEquivalentTo(expected.Reference) ||
                actual.Reference.VcsWkid != expected.Reference.VcsWkid ||
                actual.IsNorthFirst != expected.IsNorthFirst)
            {
                throw new FormatException(
                    $"One GML geometry holds positions in both '{first}' and '{other}'. A geometry can hold only one CRS and axis order.");
            }
        }
    }

    private static string? SrsNameAttribute(XElement element)
        => element.Attribute("srsName")?.Value is { } name && !string.IsNullOrWhiteSpace(name) ? name : null;

    private static string? BoundingEnvelopeSrsName(XElement element)
        => element.Elements()
            .Where(child => child.Name.LocalName == "boundedBy")
            .Elements()
            .Select(SrsNameAttribute)
            .FirstOrDefault(name => name is not null);

    private static bool IsEnvelope(XElement element)
        => GmlNamespaces.IsGml(element) && element.Name.LocalName == "Envelope";

    private static NtsGeometry ReadCoordinates(XElement element, CrsName? crs, GeometryFactory factory)
    {
        var geometry = new GmlGeometryBuilder(factory).Build(element);
        if (crs?.IsNorthFirst == true)
        {
            geometry.Apply(SwapXyCoordinateFilter.Instance);
        }

        return geometry;
    }

    private static Envelope? ReadEnvelope(XElement element, CrsName? crs)
    {
        var lower = ReadCorner(element, "lowerCorner");
        var upper = ReadCorner(element, "upperCorner");
        if (lower is null || upper is null)
        {
            return null;
        }

        return crs?.IsNorthFirst == true
            ? ExtentCorners.ToEnvelope(new Coordinate(lower[1], lower[0]), new Coordinate(upper[1], upper[0]), crs.Reference)
            : ExtentCorners.ToEnvelope(new Coordinate(lower[0], lower[1]), new Coordinate(upper[0], upper[1]), crs?.Reference);
    }

    private static double[]? ReadCorner(XElement envelope, string name)
    {
        var corner = envelope.Elements().FirstOrDefault(element => element.Name.LocalName == name);
        if (corner is null)
        {
            return null;
        }

        var values = GmlPositions.SplitValues(corner);
        return values.Length >= 2
            ? Array.ConvertAll(values, value => double.Parse(value, CultureInfo.InvariantCulture))
            : throw new FormatException($"GML '{name}' holds {values.Length} values instead of at least two.");
    }
}
