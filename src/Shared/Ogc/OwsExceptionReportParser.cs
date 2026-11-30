// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Xml;
using System.Xml.Linq;

namespace Honua.Sdk.Internal.Ogc;

internal sealed record OwsExceptionReportData(
    string ExceptionCode,
    string? ExceptionText,
    string? Locator);

internal static class OwsExceptionReportParser
{
    public static OwsExceptionReportData? TryParse(string? body)
    {
        if (string.IsNullOrWhiteSpace(body) || !body.Contains("ExceptionReport", StringComparison.Ordinal))
        {
            return null;
        }

        try
        {
            var root = XDocument.Parse(body).Root;
            return root is null || root.Name.LocalName != "ExceptionReport"
                ? null
                : ParseExceptionElement(root);
        }
        catch (XmlException)
        {
            return null;
        }
    }

    private static OwsExceptionReportData? ParseExceptionElement(XElement root)
    {
        var exception = root.Elements().FirstOrDefault(static e => e.Name.LocalName == "Exception");
        if (exception is null)
        {
            return null;
        }

        var exceptionCode = exception.Attribute("exceptionCode")?.Value ?? "NoApplicableCode";
        var locator = exception.Attribute("locator")?.Value;
        var rawText = exception.Elements().FirstOrDefault(static e => e.Name.LocalName == "ExceptionText")?.Value;
        var exceptionText = string.IsNullOrWhiteSpace(rawText) ? null : rawText.Trim();

        return new OwsExceptionReportData(exceptionCode, exceptionText, locator);
    }
}
