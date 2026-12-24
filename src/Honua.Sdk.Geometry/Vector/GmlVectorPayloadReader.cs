// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Globalization;
using System.Xml;
using System.Xml.Linq;
using Honua.Sdk.Geometry.Vector.Internal;
using NetTopologySuite.Geometries;

namespace Honua.Sdk.Geometry.Vector;

/// <summary>
/// Reads GML feature payloads into typed vector features.
/// </summary>
public sealed class GmlVectorPayloadReader : IVectorPayloadReader
{
    private const int DeepestNesting = 256;

    /// <summary>Shared stateless reader instance.</summary>
    public static GmlVectorPayloadReader Instance { get; } = new();

    /// <inheritdoc />
    public VectorPayloadFormat Format => VectorPayloadFormat.Gml;

    /// <inheritdoc />
    public async Task<VectorPayloadFeatureSet> ReadAsync(
        Stream stream,
        VectorPayloadReadOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(stream);

        var settings = new XmlReaderSettings
        {
            Async = true,
            DtdProcessing = DtdProcessing.Prohibit,
            XmlResolver = null
        };

        using var reader = XmlReader.Create(stream, settings);
        var document = await XDocument.LoadAsync(reader, LoadOptions.None, cancellationToken).ConfigureAwait(false);
        return Read(document, options);
    }

    /// <summary>
    /// Reads a GML payload from an XML document.
    /// </summary>
    public VectorPayloadFeatureSet Read(XDocument document, VectorPayloadReadOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(document);

        var root = document.Root ?? throw new XmlException("GML vector payload has no root element.");
        RequireBoundedNesting(root);
        var elements = GmlFeatureElements.Find(root).ToList();
        var textColumns = GmlFeatureElements.FindTextColumns(elements);
        var features = elements
            .ConvertAll(element => ReadFeature(element, options?.GeometryFactory, textColumns));
        var numberReturned = TryReadInt(root.Attribute("numberReturned")?.Value) ?? features.Count;
        if (features.Count == 0 && numberReturned > 0)
        {
            throw new FormatException(
                $"The GML document reports {numberReturned} returned features, but '{root.Name.LocalName}' holds none that can be read.");
        }

        var numberMatched = TryReadInt64(root.Attribute("numberMatched")?.Value);
        return new VectorPayloadFeatureSet
        {
            Format = Format,
            Features = features,
            NumberMatched = numberMatched,
            NumberReturned = numberReturned,
            HasMoreResults = HasMoreResults(root, numberMatched, (options?.StartIndex ?? 0L) + numberReturned),
            Extent = GmlGeometryElements.ReadExtent(GmlFeatureElements.FindCollection(root)),
            Crs = root.DescendantsAndSelf()
                .Select(element => element.Attribute("srsName")?.Value)
                .FirstOrDefault(value => !string.IsNullOrWhiteSpace(value))
        }.ApplyQuery(options?.Query);
    }

    // The elements are read recursively, and a stack overflow cannot be caught.
    private static void RequireBoundedNesting(XElement element, int depth = 0)
    {
        if (depth > DeepestNesting)
        {
            throw new NotSupportedException($"The GML document nests elements deeper than {DeepestNesting} levels.");
        }

        foreach (var child in element.Elements())
        {
            RequireBoundedNesting(child, depth + 1);
        }
    }

    // A server that writes page links ends them with a page that has no next link.
    private static bool HasMoreResults(XElement root, long? numberMatched, long endOfPage)
        => !string.IsNullOrWhiteSpace(root.Attribute("next")?.Value) ||
           (root.Attribute("previous") is null && endOfPage < numberMatched);

    private static VectorPayloadFeature ReadFeature(XElement element, GeometryFactory? geometryFactory, IReadOnlySet<string> textColumns)
    {
        if (GmlGeometryElements.IsGeometry(element))
        {
            return new VectorPayloadFeature
            {
                Geometry = GmlGeometryElements.Read(element, geometryFactory),
                NativeTypeName = element.Name.LocalName,
                Crs = GmlGeometryElements.ReadSrsName(element)
            };
        }

        var geometryElement = GmlFeatureElements.FindGeometry(element);
        return new VectorPayloadFeature
        {
            Id = GmlFeatureElements.ReadId(element),
            Attributes = GmlFeatureElements.ReadAttributes(element, geometryElement, textColumns),
            Geometry = geometryElement is null ? null : GmlGeometryElements.Read(geometryElement, geometryFactory),
            NativeTypeName = element.Name.LocalName,
            Crs = geometryElement is null ? null : GmlGeometryElements.ReadSrsName(geometryElement)
        };
    }

    private static int? TryReadInt(string? value)
        => int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed) ? parsed : null;

    private static long? TryReadInt64(string? value)
        => long.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed) ? parsed : null;
}
