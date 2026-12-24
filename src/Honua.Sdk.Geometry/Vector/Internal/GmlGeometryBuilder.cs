// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Xml.Linq;
using NetTopologySuite.Geometries;
using NetTopologySuite.IO.GML2;
using NtsGeometry = NetTopologySuite.Geometries.Geometry;

namespace Honua.Sdk.Geometry.Vector.Internal;

// Builds a geometry from GML elements. The coordinate reader reads points and lines, and the other geometries are composed of them.
internal sealed class GmlGeometryBuilder(GeometryFactory factory)
{
    private static readonly XNamespace XLink = "http://www.w3.org/1999/xlink";

    public NtsGeometry Build(XElement element) => element.Name.LocalName switch
    {
        "MultiGeometry" or "GeometryCollection" => factory.CreateGeometryCollection([.. MembersOf(element).Select(Build)]),
        "MultiPoint" => factory.CreateMultiPoint([.. MembersOf(element).Select(Read).Cast<Point>()]),
        "MultiCurve" or "MultiLineString" => factory.CreateMultiLineString([.. MembersOf(element).Select(BuildLine)]),
        "MultiSurface" or "MultiPolygon" => factory.CreateMultiPolygon([.. MembersOf(element).SelectMany(BuildPolygons)]),
        "Curve" or "CompositeCurve" => BuildLine(element),
        "Polygon" => BuildPolygon(element),
        "Surface" or "CompositeSurface" or "PolyhedralSurface" or "TriangulatedSurface" or "Tin" => BuildSurface(element),
        "LineString" => BuildLine(element),
        "LinearRing" => BuildRing(element),
        "Point" or "Envelope" => Read(element),
        _ => throw Unsupported(element),
    };

    private static NotSupportedException Unsupported(XElement element)
        => new($"The GML element '{element.Name.LocalName}' is not supported in a geometry.");

    private static IEnumerable<XElement> MembersOf(XElement collection)
        => collection.Elements().Where(IsMemberProperty).SelectMany(ContentOf);

    private static bool IsMemberProperty(XElement element)
        => element.Name.LocalName.EndsWith("Member", StringComparison.Ordinal) ||
           element.Name.LocalName.EndsWith("Members", StringComparison.Ordinal);

    private static IEnumerable<XElement> ContentOf(XElement property)
        => property.Attribute(XLink + "href") is { } reference && !property.HasElements
            ? throw new NotSupportedException(
                $"The GML element '{property.Name.LocalName}' refers to '{reference.Value}' instead of holding the geometry.")
            : property.Elements();

    private static IEnumerable<XElement> ChildrenOf(XElement element, params string[] names)
        => element.Elements().Where(child => names.Contains(child.Name.LocalName)).SelectMany(ContentOf);

    private LineString BuildLine(XElement element) => factory.CreateLineString(ReadLine(element));

    private Coordinate[] ReadLine(XElement element) => element.Name.LocalName switch
    {
        "LineString" or "LinearRing" => ReadPositions(element),
        "Curve" => CurvePositions.Join(ChildrenOf(element, "segments").Select(ReadSegment)),
        "CompositeCurve" or "Ring" => CurvePositions.Join(MembersOf(element).Select(ReadLine)),
        _ => throw Unsupported(element),
    };

    private Coordinate[] ReadSegment(XElement segment) => segment.Name.LocalName switch
    {
        "LineStringSegment" => ReadPositions(segment),
        "Arc" or "ArcString" => CurvePositions.FromArcs(ReadPositions(segment)),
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
            ChildrenOf(element, "patches", "polygonPatches", "trianglePatches").SelectMany(BuildPolygons),
        "CompositeSurface" => MembersOf(element).SelectMany(BuildPolygons),
        _ => throw Unsupported(element),
    };

    private Polygon BuildPolygon(XElement element)
    {
        var shell = ChildrenOf(element, "exterior", "outerBoundaryIs").Select(BuildRing).SingleOrDefault();
        LinearRing[] holes = [.. ChildrenOf(element, "interior", "innerBoundaryIs").Select(BuildRing)];
        return factory.CreatePolygon(shell, holes);
    }

    private LinearRing BuildRing(XElement element) => factory.CreateLinearRing(ReadLine(element));

    private Coordinate[] ReadPositions(XElement element)
        => Read(new XElement(element.Name.Namespace + "LineString", element.Attributes(), element.Nodes())).Coordinates;

    private NtsGeometry Read(XElement element) => new GMLReader(factory).Read(new XDocument(new XElement(element)));
}
