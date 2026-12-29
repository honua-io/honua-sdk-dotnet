// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text.Json;
using Honua.Sdk.Abstractions.Features;
using Honua.Sdk.GeoServices.FeatureServer.Models;
using Honua.Sdk.Geometry;

namespace Honua.Sdk.GeoServices.FeatureServer;

public sealed partial class HonuaFeatureServerClient
{
    /// <summary>Executes a provider-neutral feature query against a FeatureServer layer.</summary>
    public async Task<FeatureQueryResult> QueryAsync(
        FeatureQueryRequest request, CancellationToken cancellationToken = default)
    {
        var (serviceId, layerId, query) = BuildFeatureServerQuery(request);
        var response = await QueryAsync(serviceId, layerId, query, cancellationToken).ConfigureAwait(false);
        return ToFeatureQueryResult(response, request, query);
    }

    /// <summary>Streams provider-neutral query result pages from a FeatureServer layer.</summary>
    public IAsyncEnumerable<FeatureQueryResult> QueryPagesAsync(
        FeatureQueryRequest request, CancellationToken cancellationToken = default)
        => ReadQueryPagesAsync(request, cancellationToken).TakeRequestedAsync(request, cancellationToken);

    private async IAsyncEnumerable<FeatureQueryResult> ReadQueryPagesAsync(
        FeatureQueryRequest request, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var (serviceId, layerId, query) = BuildFeatureServerQuery(request);
        await foreach (var page in QueryPagesAsync(serviceId, layerId, query, cancellationToken).ConfigureAwait(false))
        {
            yield return ToFeatureQueryResult(page, request, query);
        }
    }

    private static (string ServiceId, int LayerId, FeatureServerQueryParams Query) BuildFeatureServerQuery(
        FeatureQueryRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        EnsureSupportedFilterLanguage(request.FilterLanguage);
        var (serviceId, layerId) = GetQuerySource(request);

        var query = new FeatureServerQueryParams
        {
            Where = request.Filter,
            OutFields = request.Fields is { Count: > 0 } ? string.Join(",", request.Fields) : null,
            ObjectIds = ResolveObjectIds(request),
            OrderByFields = request.OrderBy,
            ReturnGeometry = request.IncludeGeometry,
            ResultOffset = request.Offset,
            ResultRecordCount = request.RowsPerPage(),
            Time = BuildFeatureServerTime(request.TimeFilter),
            TimeRelation = ToFeatureServerTimeRelation(request.TimeFilter),
            OutStatistics = BuildFeatureServerOutStatistics(request.OutStatistics),
            GroupByFieldsForStatistics = request.GroupBy is { Count: > 0 } ? string.Join(",", request.GroupBy) : null,
            Having = request.Having,
            ReturnDistinctValues = request.ReturnDistinct,
            ReturnCountOnly = request.ReturnCountOnly,
            ReturnIdsOnly = request.ReturnIdsOnly,
            ReturnExtentOnly = request.ReturnExtentOnly,
            SpatialFilter = BuildSpatialFilter(request.SpatialFilter, request.Bbox),
            OutSR = CrsRequestText.ToWkid(request.OutputCrs),
            InSR = CrsRequestText.ToWkid(request.SpatialFilter?.Crs ?? request.Bbox?.Crs),
            GdbVersion = request.VersionName,
        };

        // GeoServices ignores the requested window in returnIdsOnly mode.
        if (request is { ReturnIdsOnly: true, ReturnCountOnly: not true, ReturnExtentOnly: not true }
            && (request.Offset > 0 || request.RowsPerPage().HasValue || !string.IsNullOrWhiteSpace(request.OrderBy)))
        {
            query = query with { ReturnIdsOnly = false, ReturnGeometry = false, OutFields = "*" };
        }

        return (serviceId, layerId, query);
    }

    private static (string ServiceId, int LayerId) GetQuerySource(FeatureQueryRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.Source.ServiceId))
        {
            throw new ArgumentException("A service ID is required for FeatureServer queries.", nameof(request));
        }

        if (!request.Source.LayerId.HasValue)
        {
            throw new ArgumentException("A layer ID is required for FeatureServer queries.", nameof(request));
        }

        return (request.Source.ServiceId, request.Source.LayerId.Value);
    }

    private static void EnsureSupportedFilterLanguage(FeatureFilterLanguage language)
    {
        if (language is not FeatureFilterLanguage.ProviderDefault and not FeatureFilterLanguage.SqlWhere)
        {
            throw new NotSupportedException("FeatureServer queries support provider-default or SQL WHERE filters.");
        }
    }

    private static IReadOnlyList<long>? ResolveObjectIds(FeatureQueryRequest request)
    {
        if (request.Ids is { Count: > 0 })
        {
            return request.Ids;
        }

        if (request.FeatureIds is not { Count: > 0 })
        {
            return request.SelectsNoRows() ? [] : null;
        }

        var objectIds = new List<long>(request.FeatureIds.Count);
        foreach (var featureId in request.FeatureIds)
        {
            if (!long.TryParse(featureId, NumberStyles.Integer, CultureInfo.InvariantCulture, out var objectId))
            {
                throw new ArgumentException("FeatureServer feature IDs must be numeric object IDs.", nameof(request));
            }

            objectIds.Add(objectId);
        }

        return objectIds;
    }

    private static string? BuildFeatureServerTime(FeatureTimeFilter? timeFilter)
    {
        if (timeFilter is null)
        {
            return null;
        }

        if (timeFilter.End is not { } end)
        {
            return timeFilter.Start.ToUnixTimeMilliseconds().ToString(CultureInfo.InvariantCulture);
        }

        if (end < timeFilter.Start)
        {
            throw new ArgumentException("Feature query time filter end must be greater than or equal to start.", nameof(timeFilter));
        }

        return string.Create(
            CultureInfo.InvariantCulture,
            $"{timeFilter.Start.ToUnixTimeMilliseconds()},{end.ToUnixTimeMilliseconds()}");
    }

    private static TimeRelation? ToFeatureServerTimeRelation(FeatureTimeFilter? timeFilter)
    {
        return timeFilter?.Relation switch
        {
            FeatureTimeRelation.Overlaps => TimeRelation.Overlaps,
            FeatureTimeRelation.AfterStartWithinEnd => TimeRelation.AfterStartWithinEnd,
            FeatureTimeRelation.Within => TimeRelation.Within,
            _ => null,
        };
    }

    private static string? BuildFeatureServerOutStatistics(IReadOnlyList<FeatureQueryStatistic>? statistics)
    {
        if (statistics is not { Count: > 0 })
        {
            return null;
        }

        var definitions = statistics.Select(statistic => new FeatureServerStatisticDefinition
        {
            StatisticType = ToFeatureServerStatisticType(statistic.StatisticType),
            OnStatisticField = statistic.OnField,
            OutStatisticFieldName = statistic.OutField,
        }).ToArray();

        return JsonSerializer.Serialize(
            definitions,
            FeatureServerJsonContext.Default.FeatureServerStatisticDefinitionArray);
    }

    private static string ToFeatureServerStatisticType(FeatureStatisticType statisticType) => statisticType switch
    {
        FeatureStatisticType.Count => "count",
        FeatureStatisticType.Sum => "sum",
        FeatureStatisticType.Min => "min",
        FeatureStatisticType.Max => "max",
        FeatureStatisticType.Average => "avg",
        FeatureStatisticType.StandardDeviation => "stddev",
        FeatureStatisticType.Variance => "var",
        _ => throw new ArgumentOutOfRangeException(
            nameof(statisticType),
            statisticType,
            "Feature statistic type must be specified."),
    };

    private FeatureQueryResult ToFeatureQueryResult(
        FeatureServerQueryResponse response, FeatureQueryRequest request, FeatureServerQueryParams query)
    {
        var projectIds = request.ReturnIdsOnly is true && query.ReturnIdsOnly is false;
        var features = projectIds
            ? []
            : response.Features?.Select(feature => ToFeatureRecord(feature, response.ObjectIdFieldName)).ToList() ?? [];
        var objectIds = response.ObjectIds;
        if (projectIds && response.Features is { Count: > 0 })
        {
            objectIds = ReadNumericObjectIds(ReadPageObjectIds(response, query));
        }

        return new FeatureQueryResult
        {
            ProviderName = ProviderName,
            Features = features,
            NumberMatched = response.Count,
            NumberReturned = features.Count,
            ObjectIds = objectIds ?? [],
            Extent = ToFeatureBoundingBox(response.Extent, fallbackCrs: null),
            Crs = response.SpatialReference is { } reference
                ? StatedCrs.FromCodes(reference.Wkid, reference.LatestWkid, reference.LatestWkt ?? reference.Wkt)
                : null,
            HasMoreResults = response.ExceededTransferLimit,
            ObjectIdFieldName = response.ObjectIdFieldName,
        };
    }

    private static long[] ReadNumericObjectIds(List<string>? objectIds)
    {
        const string notNumeric = "The feature page did not include a numeric object ID for every row.";
        return objectIds is null
            ? throw new InvalidOperationException(notNumeric)
            : [.. objectIds.Select(static text => long.TryParse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var objectId)
                ? objectId
                : throw new InvalidOperationException(notNumeric))];
    }

    private static FeatureRecord ToFeatureRecord(FeatureServerFeature feature, string? objectIdFieldName)
    {
        return new FeatureRecord
        {
            Id = TryGetFeatureId(feature, objectIdFieldName),
            Attributes = feature.Attributes?.ToDictionary(
                kvp => kvp.Key,
                kvp => kvp.Value.Clone()) ?? new Dictionary<string, JsonElement>(),
            Geometry = feature.Geometry.HasValue ? feature.Geometry.Value.Clone() : null,
        };
    }

    private static string? TryGetFeatureId(FeatureServerFeature feature, string? objectIdFieldName)
    {
        if (feature.Attributes is null || string.IsNullOrWhiteSpace(objectIdFieldName))
        {
            return null;
        }

        return feature.Attributes.TryGetValue(objectIdFieldName, out var idElement)
            ? JsonElementToString(idElement)
            : null;
    }

    private static string? JsonElementToString(JsonElement element)
    {
        return element.ValueKind switch
        {
            JsonValueKind.String => element.GetString(),
            JsonValueKind.Number => element.GetRawText(),
            _ => null,
        };
    }
}
