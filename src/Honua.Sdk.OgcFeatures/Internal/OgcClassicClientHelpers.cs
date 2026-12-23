// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Net;
using System.Xml;
using System.Xml.Linq;
using Honua.Sdk.Abstractions.Http;

namespace Honua.Sdk.OgcFeatures.Internal;

internal static class OgcClassicClientHelpers
{
    private static readonly XmlReaderSettings SafeXmlSettings = new()
    {
        DtdProcessing = DtdProcessing.Prohibit,
        XmlResolver = null,
    };

    internal static string NormalizeBasePath(string? basePath)
    {
        if (string.IsNullOrWhiteSpace(basePath))
        {
            return string.Empty;
        }

        var trimmed = basePath.Trim().TrimEnd('/');
        if (trimmed.Length == 0)
        {
            return string.Empty;
        }

        return trimmed[0] == '/' ? trimmed : "/" + trimmed;
    }

    // A relative URL that starts with two slashes names another host, so the path starts with one.
    internal static string PathOf(Uri? baseAddress)
        => baseAddress?.AbsolutePath.Trim('/') is { Length: > 0 } path ? $"/{path}" : string.Empty;

    internal static void AddQueryParamIfValue(List<string> parts, string rawKey, string? value)
    {
        if (!string.IsNullOrWhiteSpace(value))
        {
            parts.Add($"{rawKey}={Uri.EscapeDataString(value.Trim())}");
        }
    }

    internal static void AddExtraParameters(List<string> parts, IReadOnlyDictionary<string, string>? extra)
    {
        if (extra is null || extra.Count == 0)
        {
            return;
        }

        foreach (var (key, value) in extra)
        {
            if (!string.IsNullOrWhiteSpace(key))
            {
                parts.Add($"{Uri.EscapeDataString(key)}={Uri.EscapeDataString(value ?? string.Empty)}");
            }
        }
    }

    internal static Uri BuildQueryUri(
        string endpointPathTemplate,
        string serviceId,
        IEnumerable<(string Key, string? Value)> parameters)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(serviceId);
        var endpointPath = endpointPathTemplate.Replace(
            "{serviceId}",
            Uri.EscapeDataString(serviceId.Trim()),
            StringComparison.Ordinal);

        var parts = new List<string>();
        foreach (var (key, value) in parameters)
        {
            if (value is null)
            {
                continue;
            }

            parts.Add($"{Uri.EscapeDataString(key)}={Uri.EscapeDataString(value)}");
        }

        var separator = endpointPath.Contains('?', StringComparison.Ordinal) ? '&' : '?';
        return new Uri($"{endpointPath}{separator}{string.Join('&', parts)}", UriKind.RelativeOrAbsolute);
    }

    internal static async Task<string> ReadTextOrThrowAsync(
        HttpResponseMessage response,
        long maxBytes,
        Func<HttpStatusCode, string, Exception> createTooLarge,
        CancellationToken cancellationToken)
    {
        var read = await BoundedHttpContentReader
            .TryReadStringAsync(response.Content, maxBytes, cancellationToken)
            .ConfigureAwait(false);
        if (read.Exceeded)
        {
            throw createTooLarge(response.StatusCode, $"OGC response exceeded maximum allowed size of {maxBytes} bytes.");
        }

        return read.Text ?? string.Empty;
    }

    internal static XElement ParseXmlRoot(string xml, string label)
    {
        try
        {
            using var stringReader = new StringReader(xml);
            using var xmlReader = XmlReader.Create(stringReader, SafeXmlSettings);
            return XDocument.Load(xmlReader).Root
                ?? throw new InvalidDataException($"{label} XML document had no root element.");
        }
        catch (XmlException ex)
        {
            throw new InvalidDataException($"Failed to parse {label} XML response.", ex);
        }
    }

    internal static XElement? TryParseXmlRoot(string xml)
    {
        try
        {
            using var stringReader = new StringReader(xml);
            using var xmlReader = XmlReader.Create(stringReader, SafeXmlSettings);
            return XDocument.Load(xmlReader).Root;
        }
        catch (XmlException)
        {
            return null;
        }
    }

    internal static XElement? FindChild(XElement? parent, string localName)
        => parent?.Elements().FirstOrDefault(e => e.Name.LocalName == localName);

    internal static string? FindChildValue(XElement? parent, string localName)
    {
        var raw = FindChild(parent, localName)?.Value;
        return string.IsNullOrWhiteSpace(raw) ? null : raw.Trim();
    }

    internal static List<string> ReadChildValues(XElement? parent, string localName)
        => parent is null
            ? []
            : parent.Elements()
                .Where(e => e.Name.LocalName == localName)
                .Select(static e => e.Value.Trim())
                .Where(static v => !string.IsNullOrEmpty(v))
                .ToList();
}
