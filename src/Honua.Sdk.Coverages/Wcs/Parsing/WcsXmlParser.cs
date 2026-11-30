// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Globalization;
using System.Net;
using System.Xml;
using System.Xml.Linq;
using Honua.Sdk.Coverages.Exceptions;
using Honua.Sdk.Coverages.Wcs.Models;

namespace Honua.Sdk.Coverages.Wcs.Parsing;

internal static class WcsXmlParser
{
    private const string Crs84Uri = "http://www.opengis.net/def/crs/OGC/1.3/CRS84";

    public static WcsExceptionReport? TryParseExceptionReport(string? body)
    {
        if (string.IsNullOrWhiteSpace(body) || !body.Contains("ExceptionReport", StringComparison.Ordinal))
        {
            return null;
        }

        try
        {
            var root = XDocument.Parse(body).Root;
            return root?.Name.LocalName switch
            {
                "ExceptionReport" => ParseOwsException(root),
                "ServiceExceptionReport" => ParseServiceException(root),
                _ => null,
            };
        }
        catch (XmlException)
        {
            return null;
        }
    }

    public static WcsCapabilities ParseCapabilities(string xml)
    {
        var root = ParseDocument(xml, "WCS GetCapabilities").Root!;
        var identification = FindChild(root, "ServiceIdentification");
        var provider = FindChild(root, "ServiceProvider");
        var serviceMetadata = FindChild(root, "ServiceMetadata");

        return new WcsCapabilities
        {
            Version = root.Attribute("version")?.Value,
            Title = FindChildValue(identification, "Title"),
            Abstract = FindChildValue(identification, "Abstract"),
            ProviderName = FindChildValue(provider, "ProviderName"),
            FormatsSupported = ReadElementValues(serviceMetadata?.Elements(), "formatSupported"),
            SupportedCrs = ReadElementValues(serviceMetadata?.Descendants(), "crsSupported"),
            Operations = ReadOperationNames(FindChild(root, "OperationsMetadata")),
            Coverages = ReadCoverageSummaries(FindChild(root, "Contents")),
        };
    }

    public static IReadOnlyList<WcsCoverageDescription> ParseCoverageDescriptions(string xml)
    {
        var root = ParseDocument(xml, "WCS DescribeCoverage").Root!;
        var elements = root.Name.LocalName == "CoverageDescription"
            ? [root]
            : root.Elements().Where(static e => e.Name.LocalName == "CoverageDescription").ToList();

        return elements.Select(ParseCoverageDescription).ToList();
    }

    private static WcsExceptionReport? ParseOwsException(XElement root)
    {
        var exception = FindChild(root, "Exception");
        if (exception is null)
        {
            return null;
        }

        return new WcsExceptionReport
        {
            ExceptionCode = exception.Attribute("exceptionCode")?.Value ?? "NoApplicableCode",
            ExceptionText = FindChildValue(exception, "ExceptionText"),
            Locator = exception.Attribute("locator")?.Value,
        };
    }

    private static WcsExceptionReport? ParseServiceException(XElement root)
    {
        var exception = FindChild(root, "ServiceException");
        if (exception is null)
        {
            return null;
        }

        return new WcsExceptionReport
        {
            ExceptionCode = exception.Attribute("code")?.Value ?? "NoApplicableCode",
            ExceptionText = exception.Value.Trim(),
            Locator = exception.Attribute("locator")?.Value,
        };
    }

    private static List<string> ReadElementValues(IEnumerable<XElement>? elements, string localName)
        => elements is null
            ? []
            : elements
                .Where(e => e.Name.LocalName == localName)
                .Select(static e => e.Value.Trim())
                .Where(static v => !string.IsNullOrEmpty(v))
                .ToList();

    private static List<string> ReadOperationNames(XElement? operationsMetadata)
        => operationsMetadata is null
            ? []
            : operationsMetadata.Elements()
                .Where(static e => e.Name.LocalName == "Operation")
                .Select(static e => e.Attribute("name")?.Value)
                .Where(static name => !string.IsNullOrWhiteSpace(name))
                .Cast<string>()
                .ToList();

    private static List<WcsCoverageSummary> ReadCoverageSummaries(XElement? contents)
        => contents is null
            ? []
            : contents.Elements()
                .Where(static e => e.Name.LocalName == "CoverageSummary")
                .Select(ParseCoverageSummary)
                .Where(static c => c is not null)
                .Cast<WcsCoverageSummary>()
                .ToList();

    private static WcsCoverageSummary? ParseCoverageSummary(XElement element)
    {
        var coverageId = FindChildValue(element, "CoverageId");
        if (string.IsNullOrWhiteSpace(coverageId))
        {
            return null;
        }

        var wgs84Box = ParseCornerBox(FindChild(element, "WGS84BoundingBox"), "LowerCorner", "UpperCorner");
        return new WcsCoverageSummary
        {
            CoverageId = coverageId,
            Title = FindChildValue(element, "Title"),
            Abstract = FindChildValue(element, "Abstract"),
            CoverageSubtype = FindChildValue(element, "CoverageSubtype"),
            Wgs84BoundingBox = wgs84Box is null ? null : wgs84Box with { Crs = Crs84Uri },
        };
    }

    private static WcsCoverageDescription ParseCoverageDescription(XElement element)
    {
        var coverageId = FindChildValue(element, "CoverageId")
            ?? element.Attributes().FirstOrDefault(static a => a.Name.LocalName == "id")?.Value
            ?? string.Empty;
        var envelope = FindChild(FindChild(element, "boundedBy"), "Envelope");
        var boundedBy = ParseCornerBox(envelope, "lowerCorner", "upperCorner");
        var grid = FindGridElement(element);
        var gridEnvelope = grid is null ? null : FindDescendant(grid, "GridEnvelope");
        var serviceParams = FindChild(element, "ServiceParameters");

        return new WcsCoverageDescription
        {
            CoverageId = coverageId,
            CoverageSubtype = FindChildValue(serviceParams, "CoverageSubtype"),
            NativeFormat = FindChildValue(serviceParams, "nativeFormat"),
            BoundedBy = boundedBy is null ? null : boundedBy with { Crs = envelope?.Attribute("srsName")?.Value },
            AxisLabels = SplitWhitespace(FindChildValue(grid, "axisLabels") ?? envelope?.Attribute("axisLabels")?.Value),
            GridLow = ParseIntList(FindChildValue(gridEnvelope, "low")),
            GridHigh = ParseIntList(FindChildValue(gridEnvelope, "high")),
            GridOrigin = ParseDoubleList(grid is null ? null : FindDescendant(grid, "pos")?.Value),
            OffsetVectors = ReadOffsetVectors(grid),
            RangeFields = ReadRangeFields(element),
        };
    }

    private static XElement? FindGridElement(XElement description)
        => FindChild(description, "domainSet")?.Elements().FirstOrDefault(static e =>
            e.Name.LocalName is "RectifiedGrid" or "Grid" or "ReferenceableGrid");

    private static List<IReadOnlyList<double>> ReadOffsetVectors(XElement? grid)
        => grid is null
            ? []
            : grid.Elements()
                .Where(static e => e.Name.LocalName == "offsetVector")
                .Select(static e => (IReadOnlyList<double>)ParseDoubleList(e.Value))
                .ToList();

    private static List<WcsRangeField> ReadRangeFields(XElement description)
    {
        var rangeType = FindChild(description, "rangeType");
        var dataRecord = rangeType is null ? null : FindDescendant(rangeType, "DataRecord");
        return dataRecord is null
            ? []
            : dataRecord.Elements()
                .Where(static e => e.Name.LocalName == "field")
                .Select(ParseRangeField)
                .ToList();
    }

    private static WcsRangeField ParseRangeField(XElement fieldElement)
    {
        var name = fieldElement.Attribute("name")?.Value ?? string.Empty;
        var quantity = fieldElement.Elements().FirstOrDefault();
        var uom = quantity is null ? null : FindChild(quantity, "uom");
        var nilValueText = quantity is null ? null : FindDescendant(quantity, "nilValue")?.Value;

        double? noData = null;
        if (!string.IsNullOrWhiteSpace(nilValueText) &&
            double.TryParse(nilValueText.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var parsedNil) &&
            double.IsFinite(parsedNil))
        {
            noData = parsedNil;
        }

        return new WcsRangeField
        {
            Name = name,
            Label = FindChildValue(quantity, "label"),
            Description = FindChildValue(quantity, "description"),
            Definition = quantity?.Attribute("definition")?.Value,
            UnitOfMeasure = uom?.Attribute("code")?.Value,
            NoDataValue = noData,
        };
    }

    private static WcsBoundingBox? ParseCornerBox(XElement? boxElement, string lowerName, string upperName)
    {
        if (boxElement is null)
        {
            return null;
        }

        var lower = ParseDoubleList(FindChildValue(boxElement, lowerName));
        var upper = ParseDoubleList(FindChildValue(boxElement, upperName));
        if (lower.Count < 2 || upper.Count < 2)
        {
            return null;
        }

        return new WcsBoundingBox
        {
            MinX = lower[0],
            MinY = lower[1],
            MaxX = upper[0],
            MaxY = upper[1],
        };
    }

    private static XDocument ParseDocument(string xml, string operationName)
    {
        try
        {
            var doc = XDocument.Parse(xml);
            if (doc.Root is null)
            {
                throw new HonuaWcsException(
                    HttpStatusCode.OK,
                    $"{operationName} returned an empty XML document.",
                    new HonuaWcsErrorDetails { ResponseBody = xml });
            }

            return doc;
        }
        catch (XmlException ex)
        {
            throw new HonuaWcsException(
                HttpStatusCode.OK,
                $"{operationName} returned invalid XML.",
                new HonuaWcsErrorDetails { ResponseBody = xml, InnerException = ex });
        }
    }

    private static XElement? FindChild(XElement? parent, string localName)
        => parent?.Elements().FirstOrDefault(e => e.Name.LocalName == localName);

    private static XElement? FindDescendant(XElement parent, string localName)
        => parent.Descendants().FirstOrDefault(e => e.Name.LocalName == localName);

    private static string? FindChildValue(XElement? parent, string localName)
    {
        var value = FindChild(parent, localName)?.Value;
        return string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    }

    private static List<string> SplitWhitespace(string? value)
        => string.IsNullOrWhiteSpace(value)
            ? []
            : value.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).ToList();

    private static List<int> ParseIntList(string? value)
    {
        var tokens = SplitWhitespace(value);
        var values = new List<int>(tokens.Count);
        foreach (var token in tokens)
        {
            if (int.TryParse(token, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed))
            {
                values.Add(parsed);
            }
        }

        return values;
    }

    private static List<double> ParseDoubleList(string? value)
    {
        var tokens = SplitWhitespace(value);
        var values = new List<double>(tokens.Count);
        foreach (var token in tokens)
        {
            if (double.TryParse(token, NumberStyles.Float, CultureInfo.InvariantCulture, out var parsed) &&
                double.IsFinite(parsed))
            {
                values.Add(parsed);
            }
        }

        return values;
    }
}
