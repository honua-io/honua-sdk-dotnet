// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Globalization;
using System.Xml.Linq;
using Honua.Sdk.Internal.Ogc;
using Honua.Sdk.OgcFeatures.Internal;
using static Honua.Sdk.OgcFeatures.Internal.OgcClassicClientHelpers;

namespace Honua.Sdk.OgcFeatures.Wms.Internal;

internal static class WmsXmlParser
{
    internal static (string Code, string Message)? TryParseServiceException(string? body)
    {
        if (OwsExceptionReportParser.TryParse(body) is { } ows)
        {
            return (ows.ExceptionCode, ows.ExceptionText ?? ows.ExceptionCode);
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
        return (code, message);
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
                .Select(ParseLayer)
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

    private static WmsLayerInfo ParseLayer(XElement element)
    {
        var queryableAttr = element.Attribute("queryable")?.Value;
        var queryable = string.Equals(queryableAttr, "1", StringComparison.Ordinal)
            || string.Equals(queryableAttr, "true", StringComparison.OrdinalIgnoreCase);

        var crsValues = element.Elements()
            .Where(static e => e.Name.LocalName is "CRS" or "SRS")
            .Select(static e => e.Value.Trim())
            .Where(static v => !string.IsNullOrEmpty(v))
            .ToList();

        var styles = element.Elements()
            .Where(static e => e.Name.LocalName == "Style")
            .Select(static s => new WmsStyle
            {
                Name = FindChildValue(s, "Name") ?? string.Empty,
                Title = FindChildValue(s, "Title"),
            })
            .Where(static s => !string.IsNullOrEmpty(s.Name))
            .ToList();

        var childLayers = element.Elements()
            .Where(static e => e.Name.LocalName == "Layer")
            .Select(ParseLayer)
            .ToList();

        return new WmsLayerInfo
        {
            Name = FindChildValue(element, "Name"),
            Title = FindChildValue(element, "Title"),
            Abstract = FindChildValue(element, "Abstract"),
            Queryable = queryable,
            SupportedCrs = crsValues,
            Styles = styles,
            GeographicBoundingBox = ParseGeographicBoundingBox(element),
            Layers = childLayers,
        };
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
        => double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out value);
}
