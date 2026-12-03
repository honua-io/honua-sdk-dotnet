// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Text.Json;
using System.Xml;
using Honua.Sdk.OgcFeatures.Wfs.Models;

namespace Honua.Sdk.OgcFeatures.Wfs.Parsing;

internal static class WfsGmlGeometryWriter
{
    internal const string GmlNs = "http://www.opengis.net/gml/3.2";

    public static void Write(XmlWriter writer, GeoJsonGeometry geometry, string? srsName)
    {
        var coords = geometry.Coordinates
            ?? throw new ArgumentException($"WFS-T geometry '{geometry.Type}' requires Coordinates.", nameof(geometry));
        switch (geometry.Type)
        {
            case "Point":
                WriteGmlPoint(writer, coords, srsName);
                break;
            case "LineString":
                WriteGmlLineString(writer, coords, srsName);
                break;
            case "Polygon":
                WriteGmlPolygon(writer, coords, srsName);
                break;
            case "MultiPoint":
                WriteGmlMultiPoint(writer, coords, srsName);
                break;
            case "MultiLineString":
                WriteGmlMultiCurve(writer, coords, srsName);
                break;
            case "MultiPolygon":
                WriteGmlMultiSurface(writer, coords, srsName);
                break;
            default:
                throw new NotSupportedException($"Unsupported WFS-T GML geometry type '{geometry.Type}'.");
        }
    }

    private static void WriteGmlPoint(XmlWriter writer, JsonElement coords, string? srsName)
    {
        writer.WriteStartElement("gml", "Point", GmlNs);
        WfsTransactionXmlBuilder.WriteOptionalAttribute(writer, "srsName", srsName);
        writer.WriteElementString("gml", "pos", GmlNs, FormatCoordinate(coords));
        writer.WriteEndElement();
    }

    private static void WriteGmlLineString(XmlWriter writer, JsonElement coords, string? srsName)
    {
        writer.WriteStartElement("gml", "LineString", GmlNs);
        WfsTransactionXmlBuilder.WriteOptionalAttribute(writer, "srsName", srsName);
        writer.WriteElementString("gml", "posList", GmlNs, FormatPosList(coords));
        writer.WriteEndElement();
    }

    private static void WriteGmlPolygon(XmlWriter writer, JsonElement rings, string? srsName)
    {
        writer.WriteStartElement("gml", "Polygon", GmlNs);
        WfsTransactionXmlBuilder.WriteOptionalAttribute(writer, "srsName", srsName);
        var ringIndex = 0;
        foreach (var ring in rings.EnumerateArray())
        {
            writer.WriteStartElement("gml", ringIndex == 0 ? "exterior" : "interior", GmlNs);
            writer.WriteStartElement("gml", "LinearRing", GmlNs);
            writer.WriteElementString("gml", "posList", GmlNs, FormatPosList(ring));
            writer.WriteEndElement();
            writer.WriteEndElement();
            ringIndex++;
        }

        writer.WriteEndElement();
    }

    private static void WriteGmlMultiPoint(XmlWriter writer, JsonElement points, string? srsName)
    {
        writer.WriteStartElement("gml", "MultiPoint", GmlNs);
        WfsTransactionXmlBuilder.WriteOptionalAttribute(writer, "srsName", srsName);
        foreach (var pt in points.EnumerateArray())
        {
            writer.WriteStartElement("gml", "pointMember", GmlNs);
            WriteGmlPoint(writer, pt, srsName: null);
            writer.WriteEndElement();
        }

        writer.WriteEndElement();
    }

    private static void WriteGmlMultiCurve(XmlWriter writer, JsonElement lines, string? srsName)
    {
        writer.WriteStartElement("gml", "MultiCurve", GmlNs);
        WfsTransactionXmlBuilder.WriteOptionalAttribute(writer, "srsName", srsName);
        foreach (var line in lines.EnumerateArray())
        {
            writer.WriteStartElement("gml", "curveMember", GmlNs);
            WriteGmlLineString(writer, line, srsName: null);
            writer.WriteEndElement();
        }

        writer.WriteEndElement();
    }

    private static void WriteGmlMultiSurface(XmlWriter writer, JsonElement polygons, string? srsName)
    {
        writer.WriteStartElement("gml", "MultiSurface", GmlNs);
        WfsTransactionXmlBuilder.WriteOptionalAttribute(writer, "srsName", srsName);
        foreach (var polygon in polygons.EnumerateArray())
        {
            writer.WriteStartElement("gml", "surfaceMember", GmlNs);
            WriteGmlPolygon(writer, polygon, srsName: null);
            writer.WriteEndElement();
        }

        writer.WriteEndElement();
    }

    private static string FormatCoordinate(JsonElement coord)
    {
        var values = new List<string>();
        foreach (var ordinate in coord.EnumerateArray())
        {
            _ = ordinate.GetDouble();
            values.Add(ordinate.GetRawText());
        }

        return string.Join(' ', values);
    }

    private static string FormatPosList(JsonElement coords)
    {
        var parts = new List<string>();
        foreach (var point in coords.EnumerateArray())
        {
            parts.Add(FormatCoordinate(point));
        }

        return string.Join(' ', parts);
    }
}
