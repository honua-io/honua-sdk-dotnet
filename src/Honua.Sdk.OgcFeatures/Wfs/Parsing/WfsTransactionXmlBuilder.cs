// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Text;
using System.Text.Json;
using System.Xml;
using System.Xml.Linq;
using Honua.Sdk.OgcFeatures.Wfs.Models;

namespace Honua.Sdk.OgcFeatures.Wfs.Parsing;

internal static class WfsTransactionXmlBuilder
{
    private const string WfsNs = "http://www.opengis.net/wfs/2.0";
    private const string FesNs = "http://www.opengis.net/fes/2.0";
    private const string GmlNs = "http://www.opengis.net/gml/3.2";

    private readonly record struct WfsNamespaceContext(string Prefix, string Uri, string? DefaultSrs);

    public static string Build(WfsTransactionRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (request.Operations is null || request.Operations.Count == 0)
        {
            throw new ArgumentException("WFS transaction must contain at least one operation.", nameof(request));
        }

        var context = new WfsNamespaceContext(
            string.IsNullOrWhiteSpace(request.FeatureNamespacePrefix) ? "honua" : request.FeatureNamespacePrefix.Trim(),
            string.IsNullOrWhiteSpace(request.FeatureNamespaceUri) ? "http://honua.io/wfs" : request.FeatureNamespaceUri.Trim(),
            request.SrsName);

        using var ms = new MemoryStream();
        var utf8NoBom = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);
        var settings = new XmlWriterSettings { OmitXmlDeclaration = false, Encoding = utf8NoBom, Indent = false };
        using (var writer = XmlWriter.Create(ms, settings))
        {
            WriteTransactionRoot(writer, request, context);
            foreach (var operation in request.Operations)
            {
                WriteOperation(writer, operation, context);
            }

            writer.WriteEndElement();
            writer.WriteEndDocument();
        }

        return utf8NoBom.GetString(ms.ToArray());
    }

    private static void WriteTransactionRoot(XmlWriter writer, WfsTransactionRequest request, WfsNamespaceContext context)
    {
        writer.WriteStartDocument();
        writer.WriteStartElement("wfs", "Transaction", WfsNs);
        writer.WriteAttributeString("service", "WFS");
        writer.WriteAttributeString("version", "2.0.0");
        writer.WriteAttributeString("xmlns", "fes", null, FesNs);
        writer.WriteAttributeString("xmlns", "gml", null, GmlNs);
        writer.WriteAttributeString("xmlns", context.Prefix, null, context.Uri);
        if (!string.IsNullOrWhiteSpace(request.ReleaseAction))
        {
            writer.WriteAttributeString("releaseAction", request.ReleaseAction.Trim());
        }

        if (!request.RollbackOnFailure)
        {
            writer.WriteAttributeString("rollbackOnFailure", "false");
        }
    }

    private static void WriteOperation(
        XmlWriter writer,
        WfsTransactionOperation operation,
        WfsNamespaceContext context)
    {
        ArgumentNullException.ThrowIfNull(operation);
        ArgumentException.ThrowIfNullOrWhiteSpace(operation.TypeName);

        switch (operation)
        {
            case WfsInsertOperation insert:
                WriteInsert(writer, insert, context);
                break;
            case WfsUpdateOperation update:
                WriteUpdate(writer, update, context);
                break;
            case WfsDeleteOperation delete:
                WriteDelete(writer, delete, context);
                break;
            default:
                throw new NotSupportedException($"Unsupported WFS transaction operation type '{operation.GetType().Name}'.");
        }
    }

    private static void WriteInsert(XmlWriter writer, WfsInsertOperation op, WfsNamespaceContext context)
    {
        var localName = ResolveLocalNameForContext(op.TypeName, context);
        writer.WriteStartElement("wfs", "Insert", WfsNs);
        WriteOptionalAttribute(writer, "handle", op.Handle);
        var srs = op.SrsName ?? context.DefaultSrs;
        WriteOptionalAttribute(writer, "srsName", srs);

        writer.WriteStartElement(context.Prefix, localName, context.Uri);
        if (op.Geometry is not null)
        {
            var geomName = string.IsNullOrWhiteSpace(op.GeometryPropertyName) ? "geom" : op.GeometryPropertyName.Trim();
            writer.WriteStartElement(context.Prefix, geomName, context.Uri);
            WriteGmlGeometry(writer, op.Geometry, srs);
            writer.WriteEndElement();
        }

        foreach (var (name, value) in op.Properties)
        {
            if (string.IsNullOrWhiteSpace(name) || value.ValueKind == JsonValueKind.Null)
            {
                continue;
            }

            writer.WriteElementString(context.Prefix, name, context.Uri, FormatPropertyValue(value));
        }

        writer.WriteEndElement();
        writer.WriteEndElement();
    }

    private static void WriteUpdate(XmlWriter writer, WfsUpdateOperation op, WfsNamespaceContext context)
    {
        ValidateFilterTarget(op.ResourceId, op.FilterXml);
        var qualifiedType = QualifyTypeName(op.TypeName, context);
        writer.WriteStartElement("wfs", "Update", WfsNs);
        writer.WriteAttributeString("typeName", qualifiedType);
        WriteOptionalAttribute(writer, "handle", op.Handle);
        var srs = op.SrsName ?? context.DefaultSrs;
        WriteOptionalAttribute(writer, "srsName", srs);

        if (op.Geometry is not null)
        {
            var geomName = string.IsNullOrWhiteSpace(op.GeometryPropertyName) ? "geom" : op.GeometryPropertyName.Trim();
            writer.WriteStartElement("wfs", "Property", WfsNs);
            writer.WriteElementString("wfs", "ValueReference", WfsNs, geomName);
            writer.WriteStartElement("wfs", "Value", WfsNs);
            WriteGmlGeometry(writer, op.Geometry, srs);
            writer.WriteEndElement();
            writer.WriteEndElement();
        }

        foreach (var (name, value) in op.Properties)
        {
            if (string.IsNullOrWhiteSpace(name))
            {
                continue;
            }

            writer.WriteStartElement("wfs", "Property", WfsNs);
            writer.WriteElementString("wfs", "ValueReference", WfsNs, name);
            if (value.ValueKind != JsonValueKind.Null)
            {
                writer.WriteElementString("wfs", "Value", WfsNs, FormatPropertyValue(value));
            }

            writer.WriteEndElement();
        }

        WriteFilter(writer, op.ResourceId, op.FilterXml);
        writer.WriteEndElement();
    }

    private static void WriteDelete(XmlWriter writer, WfsDeleteOperation op, WfsNamespaceContext context)
    {
        ValidateFilterTarget(op.ResourceId, op.FilterXml);
        var qualifiedType = QualifyTypeName(op.TypeName, context);
        writer.WriteStartElement("wfs", "Delete", WfsNs);
        writer.WriteAttributeString("typeName", qualifiedType);
        WriteOptionalAttribute(writer, "handle", op.Handle);
        WriteFilter(writer, op.ResourceId, op.FilterXml);
        writer.WriteEndElement();
    }

    private static void ValidateFilterTarget(string? resourceId, string? filterXml)
    {
        var hasResourceId = !string.IsNullOrWhiteSpace(resourceId);
        var hasFilterXml = !string.IsNullOrWhiteSpace(filterXml);
        if (!hasResourceId && !hasFilterXml)
        {
            throw new ArgumentException("WFS-T Update and Delete operations require either ResourceId or FilterXml.");
        }

        if (hasResourceId && hasFilterXml)
        {
            throw new ArgumentException("WFS-T Update and Delete operations cannot specify both ResourceId and FilterXml.");
        }
    }

    private static void WriteFilter(XmlWriter writer, string? resourceId, string? filterXml)
    {
        if (!string.IsNullOrWhiteSpace(filterXml))
        {
            var filterSettings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null };
            using var reader = XmlReader.Create(new StringReader(filterXml), filterSettings);
            var element = XElement.Load(reader);
            element.WriteTo(writer);
            return;
        }

        if (!string.IsNullOrWhiteSpace(resourceId))
        {
            writer.WriteStartElement("fes", "Filter", FesNs);
            writer.WriteStartElement("fes", "ResourceId", FesNs);
            writer.WriteAttributeString("rid", resourceId);
            writer.WriteEndElement();
            writer.WriteEndElement();
        }
    }

    private static void WriteGmlGeometry(XmlWriter writer, GeoJsonGeometry geometry, string? srsName)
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
        WriteOptionalAttribute(writer, "srsName", srsName);
        writer.WriteElementString("gml", "pos", GmlNs, FormatCoordinate(coords));
        writer.WriteEndElement();
    }

    private static void WriteGmlLineString(XmlWriter writer, JsonElement coords, string? srsName)
    {
        writer.WriteStartElement("gml", "LineString", GmlNs);
        WriteOptionalAttribute(writer, "srsName", srsName);
        writer.WriteElementString("gml", "posList", GmlNs, FormatPosList(coords));
        writer.WriteEndElement();
    }

    private static void WriteGmlPolygon(XmlWriter writer, JsonElement rings, string? srsName)
    {
        writer.WriteStartElement("gml", "Polygon", GmlNs);
        WriteOptionalAttribute(writer, "srsName", srsName);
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
        WriteOptionalAttribute(writer, "srsName", srsName);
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
        WriteOptionalAttribute(writer, "srsName", srsName);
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
        WriteOptionalAttribute(writer, "srsName", srsName);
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

    private static string FormatPropertyValue(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.String => value.GetString() ?? string.Empty,
        JsonValueKind.True => "true",
        JsonValueKind.False => "false",
        JsonValueKind.Number => value.GetRawText(),
        _ => value.GetRawText(),
    };

    internal static (string? Prefix, string LocalName) SplitTypeName(string typeName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(typeName);
        var trimmed = typeName.Trim();
        var colon = trimmed.IndexOf(':', StringComparison.Ordinal);
        if (colon < 0)
        {
            return (null, trimmed);
        }

        var prefix = trimmed[..colon];
        var local = trimmed[(colon + 1)..];
        if (string.IsNullOrWhiteSpace(prefix)
            || string.IsNullOrWhiteSpace(local)
            || local.Contains(':', StringComparison.Ordinal))
        {
            throw new ArgumentException($"Invalid WFS feature type QName '{typeName}'.", nameof(typeName));
        }

        return (prefix, local);
    }

    private static string ResolveLocalNameForContext(string typeName, WfsNamespaceContext context)
    {
        var (prefix, local) = SplitTypeName(typeName);
        EnsurePrefixMatchesContext(prefix, typeName, context);
        return local;
    }

    private static string QualifyTypeName(string typeName, WfsNamespaceContext context)
    {
        var (prefix, local) = SplitTypeName(typeName);
        EnsurePrefixMatchesContext(prefix, typeName, context);
        return prefix is null ? local : $"{prefix}:{local}";
    }

    private static void EnsurePrefixMatchesContext(string? prefix, string typeName, WfsNamespaceContext context)
    {
        if (prefix is not null && !string.Equals(prefix, context.Prefix, StringComparison.Ordinal))
        {
            throw new ArgumentException(
                $"WFS feature type '{typeName}' uses prefix '{prefix}', which does not match FeatureNamespacePrefix '{context.Prefix}'. Set FeatureNamespacePrefix and FeatureNamespaceUri on WfsTransactionRequest.",
                nameof(typeName));
        }
    }

    private static void WriteOptionalAttribute(XmlWriter writer, string name, string? value)
    {
        if (!string.IsNullOrWhiteSpace(value))
        {
            writer.WriteAttributeString(name, value.Trim());
        }
    }
}
