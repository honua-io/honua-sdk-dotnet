// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Globalization;
using System.Xml;
using System.Xml.Linq;

namespace Honua.Sdk.OgcFeatures.Wmts.Internal;

internal static class WmtsXmlParser
{
    internal static WmtsCapabilities ParseCapabilities(string xml)
    {
        var root = ParseXmlRoot(xml, "WMTS GetCapabilities");
        var identification = FindChild(root, "ServiceIdentification");
        var contents = FindChild(root, "Contents");

        var layers = contents is null
            ? []
            : contents.Elements()
                .Where(static e => e.Name.LocalName == "Layer")
                .Select(ParseLayer)
                .Where(static l => l is not null)
                .Cast<WmtsLayerInfo>()
                .ToList();

        var matrixSets = contents is null
            ? []
            : contents.Elements()
                .Where(static e => e.Name.LocalName == "TileMatrixSet")
                .Select(ParseTileMatrixSet)
                .Where(static m => m is not null)
                .Cast<WmtsTileMatrixSet>()
                .ToList();

        return new WmtsCapabilities
        {
            Version = root.Attribute("version")?.Value,
            Title = FindChildValue(identification, "Title"),
            Abstract = FindChildValue(identification, "Abstract"),
            Layers = layers,
            TileMatrixSets = matrixSets,
        };
    }

    private static WmtsLayerInfo? ParseLayer(XElement element)
    {
        var identifier = FindChildValue(element, "Identifier");
        if (string.IsNullOrWhiteSpace(identifier))
        {
            return null;
        }

        var styles = element.Elements()
            .Where(static e => e.Name.LocalName == "Style")
            .Select(static s => new WmtsStyle
            {
                Identifier = FindChildValue(s, "Identifier") ?? string.Empty,
                IsDefault = string.Equals(s.Attribute("isDefault")?.Value, "true", StringComparison.OrdinalIgnoreCase),
            })
            .Where(static s => !string.IsNullOrEmpty(s.Identifier))
            .ToList();

        var matrixSets = element.Elements()
            .Where(static e => e.Name.LocalName == "TileMatrixSetLink")
            .Select(static l => FindChildValue(l, "TileMatrixSet"))
            .Where(static id => !string.IsNullOrWhiteSpace(id))
            .Cast<string>()
            .ToList();

        return new WmtsLayerInfo
        {
            Identifier = identifier,
            Title = FindChildValue(element, "Title"),
            Abstract = FindChildValue(element, "Abstract"),
            Formats = ReadChildValues(element, "Format"),
            Styles = styles,
            TileMatrixSets = matrixSets,
        };
    }

    private static WmtsTileMatrixSet? ParseTileMatrixSet(XElement element)
    {
        var identifier = FindChildValue(element, "Identifier");
        if (string.IsNullOrWhiteSpace(identifier))
        {
            return null;
        }

        var matrices = element.Elements()
            .Where(static e => e.Name.LocalName == "TileMatrix")
            .Select(ParseTileMatrix)
            .Where(static m => m is not null)
            .Cast<WmtsTileMatrix>()
            .ToList();

        return new WmtsTileMatrixSet
        {
            Identifier = identifier,
            SupportedCrs = FindChildValue(element, "SupportedCRS"),
            WellKnownScaleSet = FindChildValue(element, "WellKnownScaleSet"),
            TileMatrices = matrices,
        };
    }

    private static WmtsTileMatrix? ParseTileMatrix(XElement element)
    {
        var identifier = FindChildValue(element, "Identifier");
        if (string.IsNullOrWhiteSpace(identifier))
        {
            return null;
        }

        var (topLeftX, topLeftY) = ParseCorner(FindChildValue(element, "TopLeftCorner"));
        return new WmtsTileMatrix
        {
            Identifier = identifier,
            ScaleDenominator = ParseDouble(FindChildValue(element, "ScaleDenominator")),
            TopLeftX = topLeftX,
            TopLeftY = topLeftY,
            TileWidth = ParseInt(FindChildValue(element, "TileWidth")),
            TileHeight = ParseInt(FindChildValue(element, "TileHeight")),
            MatrixWidth = ParseLong(FindChildValue(element, "MatrixWidth")),
            MatrixHeight = ParseLong(FindChildValue(element, "MatrixHeight")),
        };
    }

    private static (double X, double Y) ParseCorner(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return (0, 0);
        }

        var parts = raw.Split([' ', '\t'], StringSplitOptions.RemoveEmptyEntries);
        return parts.Length >= 2
            ? (ParseDouble(parts[0]), ParseDouble(parts[1]))
            : (0, 0);
    }

    private static XElement ParseXmlRoot(string xml, string label)
    {
        try
        {
            return XDocument.Parse(xml).Root
                ?? throw new InvalidDataException($"{label} XML document had no root element.");
        }
        catch (XmlException ex)
        {
            throw new InvalidDataException($"Failed to parse {label} XML response.", ex);
        }
    }

    private static XElement? FindChild(XElement? parent, string localName)
        => parent?.Elements().FirstOrDefault(e => e.Name.LocalName == localName);

    private static string? FindChildValue(XElement? parent, string localName)
    {
        var raw = FindChild(parent, localName)?.Value;
        return string.IsNullOrWhiteSpace(raw) ? null : raw.Trim();
    }

    private static List<string> ReadChildValues(XElement? parent, string localName)
        => parent is null
            ? []
            : parent.Elements()
                .Where(e => e.Name.LocalName == localName)
                .Select(static e => e.Value.Trim())
                .Where(static v => !string.IsNullOrEmpty(v))
                .ToList();

    private static double ParseDouble(string? raw)
        => double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : 0;

    private static int ParseInt(string? raw)
        => int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out var v) ? v : 0;

    private static long ParseLong(string? raw)
        => long.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out var v) ? v : 0;
}
