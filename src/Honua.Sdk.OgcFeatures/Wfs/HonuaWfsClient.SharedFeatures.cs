// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text.Json;
using Honua.Sdk.Abstractions.Features;
using Honua.Sdk.Abstractions.Http;
using Honua.Sdk.Geometry;
using Honua.Sdk.OgcFeatures.Wfs.Models;
using Honua.Sdk.OgcFeatures.Wfs.Parsing;

namespace Honua.Sdk.OgcFeatures.Wfs;

public sealed partial class HonuaWfsClient
{
    private const int ServerMaximumIdCount = 1000;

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

        var edits = capabilities.Operations.Contains("Transaction", StringComparer.Ordinal) ? WfsEditCapabilities : UndeclaredEditCapabilities;
        return descriptor with
        {
            Capabilities = BuildDiscoveredCapabilities(edits),
            Schema = BuildSourceSchema(featureType, schema) with
            {
                EditCapabilities = edits,
            },
        };
    }

    /// <summary>Executes a provider-neutral feature query over WFS.</summary>
    public async Task<FeatureQueryResult> QueryAsync(
        FeatureQueryRequest request, CancellationToken cancellationToken = default)
    {
        var query = BuildWfsQuery(request);
        if (request.SelectsNoRows())
        {
            cancellationToken.ThrowIfCancellationRequested();
            return NoRows();
        }

        if (SplitLongIdList(request, query).Length > 1)
        {
            return await QueryPagesAsync(request with { Limit = request.RowsPerPage(), MaxPages = null }, cancellationToken)
                .CollectRowsAsync(ProviderName, cancellationToken)
                .ConfigureAwait(false);
        }

        var response = await GetFeaturesAsync(query, cancellationToken).ConfigureAwait(false);
        return ToFeatureQueryResult(response, request);
    }

    /// <summary>Executes a provider-neutral feature query and streams pages over WFS.</summary>
    public IAsyncEnumerable<FeatureQueryResult> QueryPagesAsync(
        FeatureQueryRequest request, CancellationToken cancellationToken = default)
        => ReadQueryPagesAsync(request, cancellationToken).TakeRequestedAsync(request, cancellationToken);

    private FeatureQueryResult NoRows() => new() { ProviderName = ProviderName, NumberMatched = 0, NumberReturned = 0 };

    private async IAsyncEnumerable<FeatureQueryResult> ReadQueryPagesAsync(
        FeatureQueryRequest request, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var query = BuildWfsQuery(request);
        if (request.SelectsNoRows())
        {
            yield return NoRows();
            yield break;
        }

        var parts = SplitLongIdList(request, query);
        if (parts.Length > 1)
        {
            await foreach (var page in LongIdList.ReadPartsAsync(request, parts, ReadQueryPagesAsync, cancellationToken).ConfigureAwait(false))
            {
                yield return page;
            }

            yield break;
        }

        await foreach (var page in GetFeaturePagesAsync(query, cancellationToken).ConfigureAwait(false))
        {
            yield return ToFeatureQueryResult(page, request);
        }
    }

    /// <summary>Applies provider-neutral feature edits as a WFS-T 2.0 transaction.</summary>
    public Task<FeatureEditResponse> ApplyEditsAsync(FeatureEditRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        return ApplyWfsEditsAsync(request, cancellationToken);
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

    private static List<string> BuildDiscoveredCapabilities(FeatureEditCapabilities edits)
        => FeatureCapabilities.All
            .Where(FeatureProtocolCapabilities.DefaultsFor(FeatureProtocolIds.Wfs).Contains)
            .Where(capability => edits.SupportsAdds || capability != FeatureCapabilities.ApplyEdits)
            .ToList();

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
            Crs = CrsName.Crs84Uri,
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
            Count = request.RowsPerPage(),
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
            ResourceId = ResourceIds(request) is { Length: > 0 } ids ? OgcIdList.Format(ids) : null,
            PropertyName = request.Fields is { Count: > 0 } ? string.Join(",", request.Fields) : null,
            SrsName = CrsRequestText.ToOgcUriOfEitherOrder(request.OutputCrs),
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
        request.ThrowIfVersion("WFS feature queries");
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

    private FeatureQueryRequest[] SplitLongIdList(FeatureQueryRequest request, GetFeaturesRequest query)
    {
        if (ResourceIds(request) is not { Length: > 0 } ids)
        {
            return [request];
        }

        var address = _rest.AddressOf(BuildGetFeatureUrl(
            query with { ResourceId = null, Count = ServerMaximumIdCount, StartIndex = ServerMaximumIdCount }, DefaultGeoJsonHandler.MediaType));
        return LongIdList.Split(ids, IdListLimit.ForAddress(ServerMaximumIdCount, address.OriginalString.Length))
            .Select(part => request with { FeatureIds = part, Ids = null })
            .ToArray();
    }

    private static string[]? ResourceIds(FeatureQueryRequest request)
        => request.FeatureIds is { Count: > 0 } featureIds
            ? featureIds.Distinct().ToArray()
            : request.Ids?.Distinct().Select(id => id.ToString(CultureInfo.InvariantCulture)).ToArray();

    private FeatureQueryResult ToFeatureQueryResult(WfsFeatureCollection response, FeatureQueryRequest request)
    {
        if (!CrsName.TryParse(response.Crs, out _) && CrsRequestText.AsksForNorthFirst(request.OutputCrs) && response.Features.Any(static feature => feature.Geometry is not null))
        {
            throw StatedCrs.UnknownAxisOrder(request.OutputCrs);
        }

        var records = response.Features.Select(ToFeatureRecord);
        return new FeatureQueryResult
        {
            ProviderName = ProviderName,
            Features = request.IncludeGeometry is false ? records.Select(record => record with { Geometry = null }).ToList() : records.ToList(),
            NumberMatched = response.NumberMatched,
            NumberReturned = response.NumberReturned,
            Crs = response.Crs,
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
