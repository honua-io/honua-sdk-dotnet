// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Globalization;
using System.Xml.Linq;
using Honua.Sdk.Abstractions.Http;
using Honua.Sdk.Internal.Ogc;
using Honua.Sdk.OgcFeatures.Internal;
using static Honua.Sdk.OgcFeatures.Internal.OgcClassicClientHelpers;

namespace Honua.Sdk.OgcFeatures.Wms.Internal;

internal static class WmsXmlParser
{
    private const int MaxLayerDepth = 64;

    internal static OwsReport? TryParseServiceException(string? body)
    {
        if (OwsExceptionReportParser.TryParse(body) is { } ows)
        {
            return new OwsReport(ows.ExceptionCode, ows.ExceptionText ?? ows.ExceptionCode, ows.Locator);
        }

        if (string.IsNullOrWhiteSpace(body) || !body.Contains("ServiceExceptionReport", StringComparison.Ordinal))
        {
            return null;
        }

        var root = TryParseXmlRoot(body);
        if (root is null || root.Name.LocalName != "ServiceExceptionReport")
        {
            return null;
        }

        var ex = FindChild(root, "ServiceException");
        if (ex is null)
        {
            return null;
        }

        var code = ex.Attribute("code")?.Value ?? "ServiceException";
        var message = string.IsNullOrWhiteSpace(ex.Value) ? code : ex.Value.Trim();
        return new OwsReport(code, message, ex.Attribute("locator")?.Value);
    }

    internal static WmsCapabilities ParseCapabilities(string xml)
    {
        var root = ParseXmlRoot(xml, "WMS GetCapabilities");
        var service = FindChild(root, "Service");
        var capability = FindChild(root, "Capability");
        var request = FindChild(capability, "Request");
        var getMap = FindChild(request, "GetMap");
        var getFeatureInfo = FindChild(request, "GetFeatureInfo");

        var layers = capability is null
            ? []
            : capability.Elements()
                .Where(static e => e.Name.LocalName == "Layer")
                .Select(static e => ParseLayer(e, parent: null, depth: 0))
                .ToList();

        return new WmsCapabilities
        {
            Version = root.Attribute("version")?.Value,
            Title = FindChildValue(service, "Title"),
            Abstract = FindChildValue(service, "Abstract"),
            GetMapFormats = ReadChildValues(getMap, "Format"),
            GetFeatureInfoFormats = ReadChildValues(getFeatureInfo, "Format"),
            Layers = layers,
        };
    }

    private static WmsLayerInfo ParseLayer(XElement element, WmsLayerInfo? parent, int depth)
    {
        if (depth >= MaxLayerDepth)
        {
            throw new InvalidDataException($"WMS layer nesting exceeds maximum depth of {MaxLayerDepth}.");
        }
        var queryableAttr = element.Attribute("queryable")?.Value;
        var queryable = queryableAttr is null
            ? parent?.Queryable ?? false
            : string.Equals(queryableAttr, "1", StringComparison.Ordinal)
              || string.Equals(queryableAttr, "true", StringComparison.OrdinalIgnoreCase);

        var ownCrs = element.Elements()
            .Where(static e => e.Name.LocalName is "CRS" or "SRS")
            .Select(static e => e.Value.Trim())
            .Where(static v => !string.IsNullOrEmpty(v));
        var crsValues = (parent is null ? ownCrs : parent.SupportedCrs.Concat(ownCrs))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        var ownStyles = element.Elements()
            .Where(static e => e.Name.LocalName == "Style")
            .Select(static s => new WmsStyle
            {
                Name = FindChildValue(s, "Name") ?? string.Empty,
                Title = FindChildValue(s, "Title"),
            })
            .Where(static s => !string.IsNullOrEmpty(s.Name))
            .ToList();
        var styles = MergeStyles(parent?.Styles, ownStyles);

        var bbox = ParseGeographicBoundingBox(element) ?? parent?.GeographicBoundingBox;
        var current = new WmsLayerInfo
        {
            Name = FindChildValue(element, "Name"),
            Title = FindChildValue(element, "Title"),
            Abstract = FindChildValue(element, "Abstract"),
            Queryable = queryable,
            SupportedCrs = crsValues,
            Styles = styles,
            GeographicBoundingBox = bbox,
        };

        var childLayers = element.Elements()
            .Where(static e => e.Name.LocalName == "Layer")
            .Select(e => ParseLayer(e, current, depth + 1))
            .ToList();

        return current with { Layers = childLayers };
    }

    private static List<WmsStyle> MergeStyles(IReadOnlyList<WmsStyle>? parentStyles, List<WmsStyle> ownStyles)
    {
        if (parentStyles is null || parentStyles.Count == 0)
        {
            return ownStyles;
        }

        var merged = new List<WmsStyle>(parentStyles.Count + ownStyles.Count);
        var byName = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (var style in parentStyles)
        {
            byName[style.Name] = merged.Count;
            merged.Add(style);
        }

        foreach (var style in ownStyles)
        {
            if (byName.TryGetValue(style.Name, out var index))
            {
                merged[index] = style;
            }
            else
            {
                byName[style.Name] = merged.Count;
                merged.Add(style);
            }
        }

        return merged;
    }

    private static WmsGeographicBoundingBox? ParseGeographicBoundingBox(XElement layer)
    {
        var exBbox = FindChild(layer, "EX_GeographicBoundingBox");
        if (exBbox is not null
            && TryParseDouble(FindChildValue(exBbox, "westBoundLongitude"), out var west)
            && TryParseDouble(FindChildValue(exBbox, "eastBoundLongitude"), out var east)
            && TryParseDouble(FindChildValue(exBbox, "southBoundLatitude"), out var south)
            && TryParseDouble(FindChildValue(exBbox, "northBoundLatitude"), out var north))
        {
            return new WmsGeographicBoundingBox
            {
                WestBoundLongitude = west,
                EastBoundLongitude = east,
                SouthBoundLatitude = south,
                NorthBoundLatitude = north,
            };
        }

        var latLon = FindChild(layer, "LatLonBoundingBox");
        if (latLon is not null
            && TryParseDouble(latLon.Attribute("minx")?.Value, out var minX)
            && TryParseDouble(latLon.Attribute("maxx")?.Value, out var maxX)
            && TryParseDouble(latLon.Attribute("miny")?.Value, out var minY)
            && TryParseDouble(latLon.Attribute("maxy")?.Value, out var maxY))
        {
            return new WmsGeographicBoundingBox
            {
                WestBoundLongitude = minX,
                EastBoundLongitude = maxX,
                SouthBoundLatitude = minY,
                NorthBoundLatitude = maxY,
            };
        }

        return null;
    }

    private static bool TryParseDouble(string? raw, out double value)
        => double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out value) && double.IsFinite(value);
}
