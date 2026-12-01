// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text.Json;
using Honua.Sdk.Abstractions.Features;
using Honua.Sdk.OgcFeatures.Wfs.Models;
using Honua.Sdk.OgcFeatures.Wfs.Parsing;

namespace Honua.Sdk.OgcFeatures.Wfs;

public sealed partial class HonuaWfsClient
{
    /// <summary>Discovers WFS schema and capabilities for a feature source descriptor.</summary>
    public async Task<SourceDescriptor> GetDescriptorAsync(SourceDescriptor descriptor, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(descriptor);

        if (string.IsNullOrWhiteSpace(descriptor.Locator.TypeName))
        {
            throw new ArgumentException(
                "WFS descriptor discovery requires SourceDescriptor.Locator.TypeName.",
                nameof(descriptor));
        }

        var capabilities = await GetCapabilitiesAsync(cancellationToken).ConfigureAwait(false);
        var featureType = capabilities.FeatureTypes.FirstOrDefault(
            candidate => string.Equals(candidate.Name, descriptor.Locator.TypeName, StringComparison.Ordinal));
        var schema = await DescribeFeatureTypeAsync(descriptor.Locator.TypeName, cancellationToken).ConfigureAwait(false);

        return descriptor with
        {
            Capabilities = BuildDiscoveredCapabilities(),
            Schema = BuildSourceSchema(featureType, schema),
        };
    }

    /// <summary>Executes a provider-neutral feature query over WFS.</summary>
    public async Task<FeatureQueryResult> QueryAsync(
        FeatureQueryRequest request, CancellationToken cancellationToken = default)
    {
        var response = await GetFeaturesAsync(BuildWfsQuery(request), cancellationToken).ConfigureAwait(false);
        return ToFeatureQueryResult(response);
    }

    /// <summary>Executes a provider-neutral feature query and streams pages over WFS.</summary>
    public async IAsyncEnumerable<FeatureQueryResult> QueryPagesAsync(
        FeatureQueryRequest request,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var current = request;
        var startIndex = request.Offset ?? 0;
        var pageCount = 0;

        while (pageCount < MaxAutoPages)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var page = await GetFeaturesAsync(BuildWfsQuery(current), cancellationToken).ConfigureAwait(false);
            yield return ToFeatureQueryResult(page);

            // Advance by the actual features returned rather than server-reported numberReturned.
            var returnedCount = page.Features.Count;
            if (returnedCount == 0)
            {
                yield break;
            }

            startIndex += returnedCount;
            if (page.NumberMatched.HasValue && startIndex >= page.NumberMatched.Value)
            {
                yield break;
            }

            pageCount++;
            current = request with { Offset = startIndex };
        }

        throw new InvalidOperationException(
            $"Auto-pagination safety limit reached ({MaxAutoPages} pages). " +
            "Use protocol-specific manual paging for larger result sets.");
    }

    /// <summary>Throws <see cref="NotSupportedException"/> because WFS-T transactions are not supported.</summary>
    public Task<FeatureEditResponse> ApplyEditsAsync(FeatureEditRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        cancellationToken.ThrowIfCancellationRequested();
        throw new NotSupportedException(UnsupportedEditReason);
    }

    /// <summary>Throws <see cref="NotSupportedException"/> because WFS does not expose attachments.</summary>
    public Task<IReadOnlyList<FeatureAttachmentInfo>> ListAttachmentsAsync(
        FeatureAttachmentListRequest request,
        CancellationToken cancellationToken = default)
        => ThrowUnsupportedAttachmentAsync<IReadOnlyList<FeatureAttachmentInfo>>(request, cancellationToken);

    /// <summary>Throws <see cref="NotSupportedException"/> because WFS does not expose attachments.</summary>
    public Task<FeatureAttachmentContent> DownloadAttachmentAsync(
        FeatureAttachmentDownloadRequest request,
        CancellationToken cancellationToken = default)
        => ThrowUnsupportedAttachmentAsync<FeatureAttachmentContent>(request, cancellationToken);

    /// <summary>Throws <see cref="NotSupportedException"/> because WFS does not expose attachments.</summary>
    public Task<FeatureAttachmentResult> AddAttachmentAsync(
        FeatureAttachmentAddRequest request,
        CancellationToken cancellationToken = default)
        => ThrowUnsupportedAttachmentAsync<FeatureAttachmentResult>(request, cancellationToken);

    /// <summary>Throws <see cref="NotSupportedException"/> because WFS does not expose attachments.</summary>
    public Task<FeatureAttachmentResult> UpdateAttachmentAsync(
        FeatureAttachmentUpdateRequest request,
        CancellationToken cancellationToken = default)
        => ThrowUnsupportedAttachmentAsync<FeatureAttachmentResult>(request, cancellationToken);

    /// <summary>Throws <see cref="NotSupportedException"/> because WFS does not expose attachments.</summary>
    public Task<FeatureAttachmentResult> DeleteAttachmentAsync(
        FeatureAttachmentDeleteRequest request,
        CancellationToken cancellationToken = default)
        => ThrowUnsupportedAttachmentAsync<FeatureAttachmentResult>(request, cancellationToken);

    private static List<string> BuildDiscoveredCapabilities()
    {
        var capabilities = new HashSet<string>(
            FeatureProtocolCapabilities.DefaultsFor(FeatureProtocolIds.Wfs),
            StringComparer.Ordinal);
        capabilities.Remove(FeatureCapabilities.ApplyEdits);

        return FeatureCapabilities.All
            .Where(capabilities.Contains)
            .ToList();
    }

    private static SourceSchema BuildSourceSchema(WfsFeatureType? featureType, WfsFeatureTypeSchema schema)
    {
        var fields = schema.Properties.Select(ToSourceField).ToList();
        var geometryType = schema.Properties
            .Select(property => ToSourceGeometryType(property.Type))
            .FirstOrDefault(type => type != FeatureSpatialGeometryType.Unspecified);
        var primaryKey = fields.FirstOrDefault(
            field => string.Equals(field.Name, "id", StringComparison.OrdinalIgnoreCase))?.Name;

        return new SourceSchema
        {
            Fields = fields,
            PrimaryKey = primaryKey,
            GeometryType = geometryType,
            Extent = ToFeatureBoundingBox(featureType),
            SpatialReference = featureType?.DefaultCrs,
            EditCapabilities = UnsupportedEditCapabilities,
            AttachmentCapabilities = UnsupportedAttachmentCapabilities,
        };
    }

    private static Task<TResult> ThrowUnsupportedAttachmentAsync<TResult>(object request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        cancellationToken.ThrowIfCancellationRequested();
        throw new NotSupportedException(UnsupportedAttachmentReason);
    }

    private static SourceField ToSourceField(WfsSchemaProperty property)
        => new()
        {
            Name = property.Name,
            Type = property.Type,
            Nullable = property.Nillable || property.MinOccurs == 0,
            Required = property.MinOccurs > 0 && !property.Nillable,
        };

    private static FeatureSpatialGeometryType ToSourceGeometryType(string? type)
    {
        if (string.IsNullOrWhiteSpace(type) ||
            !type.Contains("gml:", StringComparison.OrdinalIgnoreCase))
        {
            return FeatureSpatialGeometryType.Unspecified;
        }

        if (type.Contains("Point", StringComparison.OrdinalIgnoreCase))
        {
            return type.Contains("Multi", StringComparison.OrdinalIgnoreCase)
                ? FeatureSpatialGeometryType.MultiPoint
                : FeatureSpatialGeometryType.Point;
        }

        if (type.Contains("Line", StringComparison.OrdinalIgnoreCase) ||
            type.Contains("Curve", StringComparison.OrdinalIgnoreCase))
        {
            return FeatureSpatialGeometryType.Polyline;
        }

        if (type.Contains("Polygon", StringComparison.OrdinalIgnoreCase) ||
            type.Contains("Surface", StringComparison.OrdinalIgnoreCase))
        {
            return FeatureSpatialGeometryType.Polygon;
        }

        if (type.Contains("Envelope", StringComparison.OrdinalIgnoreCase))
        {
            return FeatureSpatialGeometryType.Envelope;
        }

        return FeatureSpatialGeometryType.Unspecified;
    }

    private static FeatureBoundingBox? ToFeatureBoundingBox(WfsFeatureType? featureType)
    {
        if (featureType?.LowerCorner is not { } lower || featureType.UpperCorner is not { } upper)
        {
            return null;
        }

        return new FeatureBoundingBox
        {
            MinX = lower.X,
            MinY = lower.Y,
            MaxX = upper.X,
            MaxY = upper.Y,
            Crs = "http://www.opengis.net/def/crs/OGC/1.3/CRS84",
        };
    }

    private static GetFeaturesRequest BuildWfsQuery(FeatureQueryRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        EnsureSupportedFilterLanguage(request.FilterLanguage);
        EnsureSupportedSharedQueryModes(request);

        if (string.IsNullOrWhiteSpace(request.Source.TypeName))
        {
            throw new ArgumentException("A WFS type name is required for WFS feature queries.", nameof(request));
        }

        return new GetFeaturesRequest
        {
            TypeNames = request.Source.TypeName,
            Count = request.Limit,
            StartIndex = request.Offset,
            SortBy = request.OrderBy,
            Filter = request.Filter,
            Bbox = request.Bbox is null
                ? null
                : new WfsBoundingBox
                {
                    MinX = request.Bbox.MinX,
                    MinY = request.Bbox.MinY,
                    MaxX = request.Bbox.MaxX,
                    MaxY = request.Bbox.MaxY,
                    Crs = request.Bbox.Crs
                },
            ResourceId = BuildResourceId(request),
            PropertyName = request.Fields is { Count: > 0 } ? string.Join(",", request.Fields) : null,
            SrsName = request.OutputCrs,
        };
    }

    private static void EnsureSupportedFilterLanguage(FeatureFilterLanguage language)
    {
        if (language is not FeatureFilterLanguage.ProviderDefault and not FeatureFilterLanguage.FesXml)
        {
            throw new NotSupportedException("WFS feature queries support provider-default or FES XML filters.");
        }
    }

    private static void EnsureSupportedSharedQueryModes(FeatureQueryRequest request)
    {
        if (request.ReturnDistinct is true ||
            request.ReturnCountOnly is true ||
            request.ReturnIdsOnly is true ||
            request.ReturnExtentOnly is true)
        {
            throw new NotSupportedException(
                "WFS shared queries do not support distinct, count-only, IDs-only, or extent-only modes yet.");
        }

        if (request.TimeFilter is not null ||
            request.OutStatistics is { Count: > 0 } ||
            request.GroupBy is { Count: > 0 } ||
            !string.IsNullOrWhiteSpace(request.Having))
        {
            throw new NotSupportedException(
                "WFS shared queries do not support provider-neutral time filters, statistics, group-by, or having clauses yet.");
        }

        if (request.SpatialFilter is not null)
        {
            throw new NotSupportedException(
                "WFS shared queries do not support explicit geometry spatial filters yet. Use Bbox for envelope filters.");
        }
    }

    private static string? BuildResourceId(FeatureQueryRequest request)
    {
        if (request.FeatureIds is { Count: > 0 })
        {
            return string.Join(",", request.FeatureIds);
        }

        return request.ObjectIds is { Count: > 0 }
            ? string.Join(",", request.ObjectIds.Select(id => id.ToString(CultureInfo.InvariantCulture)))
            : null;
    }

    private FeatureQueryResult ToFeatureQueryResult(WfsFeatureCollection response)
    {
        return new FeatureQueryResult
        {
            ProviderName = ProviderName,
            Features = response.Features.Select(ToFeatureRecord).ToList(),
            NumberMatched = response.NumberMatched,
            NumberReturned = response.NumberReturned,
            HasMoreResults = response.HasMoreResults,
        };
    }

    private static FeatureRecord ToFeatureRecord(WfsFeature feature)
    {
        JsonElement? geometry = feature.Geometry is not null
            ? JsonSerializer.SerializeToElement(feature.Geometry, WfsJsonContext.Default.GeoJsonGeometry)
            : null;

        return new FeatureRecord
        {
            Id = feature.Id,
            Attributes = feature.Properties.ToDictionary(
                kvp => kvp.Key,
                kvp => kvp.Value.Clone()),
            Geometry = geometry,
        };
    }
}
