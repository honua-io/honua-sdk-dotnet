// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Xml.Linq;
using NetTopologySuite.Geometries;
using NtsGeometry = NetTopologySuite.Geometries.Geometry;

namespace Honua.Sdk.Geometry.Vector.Internal;

internal sealed class GmlGeometryBuilder(GeometryFactory factory)
{
    private static readonly XNamespace XLink = "http://www.w3.org/1999/xlink";

    public NtsGeometry Build(XElement element) => element.Name.LocalName switch
    {
        "MultiGeometry" or "GeometryCollection" => factory.CreateGeometryCollection([.. MembersOf(element).Select(Build)]),
        "MultiPoint" => factory.CreateMultiPoint([.. MembersOf(element).Select(BuildPoint)]),
        "MultiCurve" or "MultiLineString" => factory.CreateMultiLineString([.. MembersOf(element).Select(BuildLine)]),
        "MultiSurface" or "MultiPolygon" => factory.CreateMultiPolygon([.. MembersOf(element).SelectMany(BuildPolygons)]),
        "Curve" or "CompositeCurve" or "OrientableCurve" or "Ring" => BuildLine(element),
        "Polygon" => BuildPolygon(element),
        "OrientableSurface" or "Shell" => BuildSurface(element),
        "Surface" or "CompositeSurface" or "PolyhedralSurface" or "TriangulatedSurface" or "Tin" => BuildSurface(element),
        "LineString" => BuildLine(element),
        "LinearRing" => BuildRing(element),
        "Point" => BuildPoint(element),
        _ => throw Unsupported(element),
    };

    private static NotSupportedException Unsupported(XElement element)
        => new($"The GML element '{element.Name.LocalName}' is not supported in a geometry.");

    // Refuses a child that holds positions and that the reader does not know, so that no part goes missing.
    public static IEnumerable<XElement> KnownChildrenOf(XElement element, Func<string, bool> isKnown)
    {
        foreach (var child in element.Elements())
        {
            if (isKnown(child.Name.LocalName))
            {
                yield return child;
            }
            else if (!IsAuxiliary(child))
            {
                throw Unsupported(child);
            }
        }
    }

    private static bool IsAuxiliary(XElement child)
        => child.Name.LocalName is "boundedBy" or "controlPoint" || !child.DescendantsAndSelf().Any(GmlGeometryElements.HoldsPositions);

    private static IEnumerable<XElement> MembersOf(XElement collection)
        => KnownChildrenOf(collection, IsMemberProperty).SelectMany(ContentOf);

    private static bool IsMemberProperty(string name)
        => name.EndsWith("Member", StringComparison.Ordinal) || name.EndsWith("Members", StringComparison.Ordinal);

    public static IEnumerable<XElement> ContentOf(XElement property)
        => property.Attribute(XLink + "href") is { } reference && !property.HasElements
            ? throw new NotSupportedException(
                $"The GML element '{property.Name.LocalName}' refers to '{reference.Value}' instead of holding the geometry.")
            : property.Elements();

    private static IEnumerable<XElement> HeldIn(XElement element, params string[] properties)
        => KnownChildrenOf(element, properties.Contains).SelectMany(ContentOf);

    private LineString BuildLine(XElement element) => factory.CreateLineString(ReadLine(element));

    private Coordinate[] ReadLine(XElement element) => element.Name.LocalName switch
    {
        "LineString" or "LinearRing" => GmlPositions.Read(element),
        "Curve" => CurvePositions.Join(HeldIn(element, "segments").Select(ReadSegment)),
        "CompositeCurve" or "Ring" => CurvePositions.Join(MembersOf(element).Select(ReadLine)),
        "OrientableCurve" => ReadOrientable(element),
        _ => throw Unsupported(element),
    };

    private Coordinate[] ReadOrientable(XElement element)
    {
        var line = CurvePositions.Join(HeldIn(element, "baseCurve").Select(ReadLine));
        return element.Attribute("orientation")?.Value == "-" ? [.. line.Reverse()] : line;
    }

    private Coordinate[] ReadSegment(XElement segment) => segment.Name.LocalName switch
    {
        "LineStringSegment" => GmlPositions.Read(segment),
        "Arc" or "ArcString" => CurvePositions.FromArcs(GmlPositions.Read(segment)),
        _ => throw Unsupported(segment),
    };

    private NtsGeometry BuildSurface(XElement element)
    {
        var polygons = BuildPolygons(element).ToArray();
        return polygons.Length == 1 ? polygons[0] : factory.CreateMultiPolygon(polygons);
    }

    private IEnumerable<Polygon> BuildPolygons(XElement element) => element.Name.LocalName switch
    {
        "Polygon" or "PolygonPatch" or "Triangle" or "Rectangle" => [BuildPolygon(element)],
        "Surface" or "PolyhedralSurface" or "TriangulatedSurface" or "Tin" =>
            HeldIn(element, "patches", "polygonPatches", "trianglePatches").SelectMany(BuildPolygons),
        "OrientableSurface" => HeldIn(element, "baseSurface").SelectMany(BuildPolygons),
        "CompositeSurface" or "Shell" => MembersOf(element).SelectMany(BuildPolygons),
        _ => throw Unsupported(element),
    };

    private Polygon BuildPolygon(XElement element)
    {
        var rings = KnownChildrenOf(element, name => IsShell(name) || name is "interior" or "innerBoundaryIs").ToLookup(ring => IsShell(ring.Name.LocalName));
        LinearRing[] shells = [.. rings[true].SelectMany(ContentOf).Select(BuildRing)];
        if (shells.Length > 1)
        {
            throw new FormatException($"A GML {element.Name.LocalName} holds {shells.Length} exterior rings.");
        }

        LinearRing[] holes = [.. rings[false].SelectMany(ContentOf).Select(BuildRing)];
        return factory.CreatePolygon(shells.FirstOrDefault(), holes);
    }

    private static bool IsShell(string name) => name is "exterior" or "outerBoundaryIs";

    private LinearRing BuildRing(XElement element) => factory.CreateLinearRing(ReadLine(element));

    private Point BuildPoint(XElement element)
        => element.Name.LocalName != "Point" ? throw Unsupported(element)
            : GmlPositions.Read(element) switch
            {
                [] => factory.CreatePoint(),
                [var position] => factory.CreatePoint(position),
                var positions => throw new FormatException($"A GML Point holds {positions.Length} positions."),
            };
}
