// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Text.Json;
using Honua.Sdk.Abstractions.Features;
using Honua.Sdk.Grpc.Conversion;
using Proto = Geospatial.V1;

namespace Honua.Sdk.Grpc;

public sealed partial class HonuaGrpcClient
{
    /// <summary>Executes a gRPC feature query and returns all results in a single response.</summary>
    public Task<Models.QueryFeaturesResponse> QueryFeaturesAsync(
        Models.QueryFeaturesRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var protoRequest = ProtoAdapter.ToProtoRequest(request);
        return ExecuteUnaryAsync(
            new UnaryRpcSpec<Proto.QueryFeaturesResponse, Models.QueryFeaturesResponse>(
                "QueryFeatures",
                (metadata, deadline, token) => _client.QueryFeaturesAsync(protoRequest, metadata, deadline, token),
                ProtoAdapter.FromProtoResponse),
            cancellationToken);
    }

    /// <summary>Executes a provider-neutral feature query over gRPC.</summary>
    public async Task<FeatureQueryResult> QueryAsync(
        FeatureQueryRequest request, CancellationToken cancellationToken = default)
    {
        var grpcRequest = BuildGrpcQuery(request);
        var response = await QueryFeaturesAsync(grpcRequest, cancellationToken).ConfigureAwait(false);
        return grpcRequest.ReturnCountOnly
            ? ToCountFeatureQueryResult(response)
            : ToFeatureQueryResult(response);
    }

    private static Models.QueryFeaturesRequest BuildGrpcQuery(FeatureQueryRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        EnsureSupportedFilterLanguage(request.FilterLanguage);
        EnsureSupportedSharedQueryFacets(request);

        if (string.IsNullOrWhiteSpace(request.Source.ServiceId))
        {
            throw new ArgumentException("A service ID is required for gRPC feature queries.", nameof(request));
        }

        if (!request.Source.LayerId.HasValue)
        {
            throw new ArgumentException("A layer ID is required for gRPC feature queries.", nameof(request));
        }

        return new Models.QueryFeaturesRequest
        {
            ServiceId = request.Source.ServiceId,
            LayerId = request.Source.LayerId.Value,
            Where = request.Filter,
            Ids = ResolveObjectIds(request),
            Fields = request.Fields,
            IncludeGeometry = request.IncludeGeometry ?? true,
            OutputCrs = ParseSpatialReference(request.OutputCrs),
            Offset = request.Offset ?? 0,
            Limit = request.Limit,
            OrderBy = request.OrderBy,
            ReturnDistinct = request.ReturnDistinct ?? false,
            ReturnCountOnly = request.ReturnCountOnly ?? false,
            ReturnIdsOnly = request.ReturnIdsOnly ?? false,
            ReturnExtentOnly = request.ReturnExtentOnly ?? false,
            OutStatistics = BuildGrpcStatistics(request.OutStatistics),
            GroupBy = request.GroupBy,
            SpatialFilter = BuildSpatialFilter(request.SpatialFilter, request.Bbox),
        };
    }

    private static void EnsureSupportedFilterLanguage(FeatureFilterLanguage language)
    {
        if (language is not FeatureFilterLanguage.ProviderDefault and not FeatureFilterLanguage.SqlWhere)
        {
            throw new NotSupportedException("gRPC feature queries support provider-default or SQL WHERE filters.");
        }
    }

    private static void EnsureSupportedSharedQueryFacets(FeatureQueryRequest request)
    {
        if (request.TimeFilter is not null)
        {
            throw new NotSupportedException(
                "gRPC shared queries do not support provider-neutral time filters until the geospatial proto adds a time query contract. " +
                "Check IHonuaFeatureQueryClient.QueryCapabilities.SupportsTimeFilter or route the query through IHonuaFeatureGateway, " +
                "which forwards temporal queries to a time-capable provider (for example GeoServices FeatureServer).");
        }

        if (!string.IsNullOrWhiteSpace(request.Having))
        {
            throw new NotSupportedException(
                "gRPC shared statistics queries do not support provider-neutral having clauses yet. " +
                "Check IHonuaFeatureQueryClient.QueryCapabilities.SupportsHaving or route the query through IHonuaFeatureGateway, " +
                "which forwards having queries to a having-capable provider (for example GeoServices FeatureServer).");
        }
    }

    private static List<Models.StatisticDefinition>? BuildGrpcStatistics(
        IReadOnlyList<FeatureQueryStatistic>? statistics)
    {
        if (statistics is not { Count: > 0 })
        {
            return null;
        }

        return statistics.Select(statistic => new Models.StatisticDefinition
        {
            OnStatisticField = statistic.OnField,
            StatisticType = ToGrpcStatisticType(statistic.StatisticType),
            OutStatisticFieldName = statistic.OutField,
        }).ToList();
    }

    private static Models.StatisticType ToGrpcStatisticType(FeatureStatisticType statisticType) => statisticType switch
    {
        FeatureStatisticType.Count => Models.StatisticType.Count,
        FeatureStatisticType.Sum => Models.StatisticType.Sum,
        FeatureStatisticType.Min => Models.StatisticType.Min,
        FeatureStatisticType.Max => Models.StatisticType.Max,
        FeatureStatisticType.Average => Models.StatisticType.Avg,
        FeatureStatisticType.StandardDeviation => Models.StatisticType.Stddev,
        FeatureStatisticType.Variance => Models.StatisticType.Var,
        _ => throw new ArgumentOutOfRangeException(
            nameof(statisticType),
            statisticType,
            "Feature statistic type must be specified."),
    };

    private static IReadOnlyList<long>? ResolveObjectIds(FeatureQueryRequest request)
    {
        if (request.ObjectIds is { Count: > 0 })
        {
            return request.ObjectIds;
        }

        if (request.FeatureIds is not { Count: > 0 })
        {
            return null;
        }

        var objectIds = new List<long>(request.FeatureIds.Count);
        foreach (var featureId in request.FeatureIds)
        {
            if (!long.TryParse(featureId, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var objectId))
            {
                throw new ArgumentException("gRPC feature IDs must be numeric object IDs.", nameof(request));
            }

            objectIds.Add(objectId);
        }

        return objectIds;
    }

    private static Models.SpatialFilter? BuildSpatialFilter(
        FeatureSpatialFilter? spatialFilter,
        FeatureBoundingBox? bbox)
    {
        EnsureSingleSpatialFilter(spatialFilter, bbox);

        if (spatialFilter is not null)
        {
            return new Models.SpatialFilter
            {
                Geometry = BuildSpatialGeometry(spatialFilter),
                SpatialRelationship = ToGrpcSpatialRelationship(spatialFilter.Relationship),
                SpatialReference = ParseSpatialReference(spatialFilter.Crs),
            };
        }

        if (bbox is null)
        {
            return null;
        }

        return new Models.SpatialFilter
        {
            Geometry = new Dictionary<string, object?>
            {
                ["xmin"] = bbox.MinX,
                ["ymin"] = bbox.MinY,
                ["xmax"] = bbox.MaxX,
                ["ymax"] = bbox.MaxY,
            },
            SpatialRelationship = Models.SpatialRelationship.Intersects,
            SpatialReference = ParseSpatialReference(bbox.Crs),
        };
    }

    private static void EnsureSingleSpatialFilter(FeatureSpatialFilter? spatialFilter, FeatureBoundingBox? bbox)
    {
        if (spatialFilter is not null && bbox is not null)
        {
            throw new ArgumentException("Feature query cannot specify both Bbox and SpatialFilter.");
        }
    }

    private static IReadOnlyDictionary<string, object?> BuildSpatialGeometry(FeatureSpatialFilter spatialFilter)
    {
        var geometry = spatialFilter.Geometry;
        if (geometry.ValueKind != JsonValueKind.Object)
        {
            throw new ArgumentException("Feature query spatial filter geometry must be a JSON object.", nameof(spatialFilter));
        }

        EnsureSpatialGeometryTypeMatches(spatialFilter);

        if (ProtoAdapter.UnwrapJsonValue(geometry) is IReadOnlyDictionary<string, object?> dictionary)
        {
            return dictionary;
        }

        throw new ArgumentException("Feature query spatial filter geometry must be a JSON object.", nameof(spatialFilter));
    }

    private static void EnsureSpatialGeometryTypeMatches(FeatureSpatialFilter spatialFilter)
    {
        if (spatialFilter.GeometryType is FeatureSpatialGeometryType.Unspecified)
        {
            return;
        }

        var inferred = InferSpatialGeometryType(spatialFilter.Geometry);
        if (inferred != spatialFilter.GeometryType)
        {
            throw new ArgumentException(
                "Feature query spatial filter geometry type does not match the geometry object.",
                nameof(spatialFilter));
        }
    }

    private static FeatureSpatialGeometryType InferSpatialGeometryType(JsonElement geometry)
    {
        if (geometry.TryGetProperty("x", out _) && geometry.TryGetProperty("y", out _))
        {
            return FeatureSpatialGeometryType.Point;
        }

        if (geometry.TryGetProperty("xmin", out _) &&
            geometry.TryGetProperty("ymin", out _) &&
            geometry.TryGetProperty("xmax", out _) &&
            geometry.TryGetProperty("ymax", out _))
        {
            return FeatureSpatialGeometryType.Envelope;
        }

        if (geometry.TryGetProperty("points", out _))
        {
            return FeatureSpatialGeometryType.MultiPoint;
        }

        if (geometry.TryGetProperty("paths", out _))
        {
            return FeatureSpatialGeometryType.Polyline;
        }

        if (geometry.TryGetProperty("rings", out _))
        {
            return FeatureSpatialGeometryType.Polygon;
        }

        throw new ArgumentException(
            "Feature query spatial filter geometry type could not be inferred from the geometry object.",
            nameof(geometry));
    }

    private static Models.SpatialRelationship ToGrpcSpatialRelationship(FeatureSpatialRelationship relationship)
        => relationship switch
        {
            FeatureSpatialRelationship.Unspecified => Models.SpatialRelationship.Intersects,
            FeatureSpatialRelationship.Intersects => Models.SpatialRelationship.Intersects,
            FeatureSpatialRelationship.Within => Models.SpatialRelationship.Within,
            FeatureSpatialRelationship.Contains => Models.SpatialRelationship.Contains,
            FeatureSpatialRelationship.EnvelopeIntersects => Models.SpatialRelationship.EnvelopeIntersects,
            FeatureSpatialRelationship.Crosses => Models.SpatialRelationship.Crosses,
            FeatureSpatialRelationship.Touches => Models.SpatialRelationship.Touches,
            FeatureSpatialRelationship.Overlaps => Models.SpatialRelationship.Overlaps,
            FeatureSpatialRelationship.IndexIntersects => throw new NotSupportedException(
                "gRPC shared spatial filters do not support index-intersects relationships."),
            _ => throw new ArgumentOutOfRangeException(
                nameof(relationship),
                relationship,
                "Feature spatial relationship is not supported by gRPC shared queries."),
        };

    private static Models.SpatialReference? ParseSpatialReference(string? crs)
    {
        if (string.IsNullOrWhiteSpace(crs))
        {
            return null;
        }

        var trimmed = crs.Trim();
        if (IsCrs84(trimmed))
        {
            return new Models.SpatialReference { Wkid = 4326 };
        }

        if (int.TryParse(trimmed, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var bareWkid))
        {
            return new Models.SpatialReference { Wkid = bareWkid };
        }

        var separatorIndex = Math.Max(trimmed.AsSpan().LastIndexOf(':'), trimmed.AsSpan().LastIndexOf('/'));
        if (separatorIndex >= 0 &&
            int.TryParse(
                trimmed[(separatorIndex + 1)..],
                System.Globalization.NumberStyles.Integer,
                System.Globalization.CultureInfo.InvariantCulture,
                out var wkid))
        {
            return new Models.SpatialReference { Wkid = wkid };
        }

        return new Models.SpatialReference { Wkt = trimmed };
    }

    private static bool IsCrs84(string crs) =>
        string.Equals(crs, "CRS84", StringComparison.OrdinalIgnoreCase) ||
        crs.EndsWith("/CRS84", StringComparison.OrdinalIgnoreCase) ||
        crs.EndsWith(":CRS84", StringComparison.OrdinalIgnoreCase);

    private FeatureQueryResult ToCountFeatureQueryResult(Models.QueryFeaturesResponse response)
        => BuildFeatureQueryResult(response, numberMatched: response.Count);

    private FeatureQueryResult ToFeatureQueryResult(Models.QueryFeaturesResponse response)
        => BuildFeatureQueryResult(response, numberMatched: response.Count > 0 ? response.Count : null);

    private FeatureQueryResult BuildFeatureQueryResult(
        Models.QueryFeaturesResponse response,
        long? numberMatched)
    {
        return new FeatureQueryResult
        {
            ProviderName = ProviderName,
            Features = response.Features.Select(feature => ToFeatureRecord(feature)).ToList(),
            NumberMatched = numberMatched,
            NumberReturned = response.Features.Count,
            ObjectIds = response.ObjectIds,
            Extent = response.Extent is not null ? ToFeatureBoundingBox(response.Extent) : null,
            HasMoreResults = response.ExceededTransferLimit,
            ObjectIdFieldName = response.ObjectIdFieldName,
        };
    }

    private FeatureQueryResult ToFeatureQueryResult(Models.FeaturePage page)
    {
        return new FeatureQueryResult
        {
            ProviderName = ProviderName,
            Features = page.Features.Select(feature => ToFeatureRecord(feature)).ToList(),
            NumberReturned = page.Features.Count,
            HasMoreResults = !page.IsLastPage,
            ObjectIdFieldName = string.IsNullOrWhiteSpace(page.ObjectIdFieldName) ? null : page.ObjectIdFieldName,
        };
    }

    private static FeatureBoundingBox ToFeatureBoundingBox(Models.Extent extent)
    {
        return new FeatureBoundingBox
        {
            MinX = extent.Xmin,
            MinY = extent.Ymin,
            MaxX = extent.Xmax,
            MaxY = extent.Ymax,
            Crs = extent.SpatialReference?.Wkid > 0
                ? string.Create(
                    System.Globalization.CultureInfo.InvariantCulture,
                    $"EPSG:{extent.SpatialReference.Wkid}")
                : null,
        };
    }

    private static FeatureRecord ToFeatureRecord(Models.Feature feature)
    {
        JsonElement? geometry = feature.Geometry is not null
            ? GrpcJsonSerializer.SerializeDictionaryOmittingNulls(feature.Geometry)
            : null;

        return new FeatureRecord
        {
            Id = feature.Id.ToString(System.Globalization.CultureInfo.InvariantCulture),
            Attributes = feature.Attributes.ToDictionary(
                kvp => kvp.Key,
                kvp => ToJsonElement(kvp.Value)),
            Geometry = geometry,
        };
    }

    private static JsonElement ToJsonElement(object? value)
        => GrpcJsonSerializer.SerializeValueOmittingNulls(value);
}
