// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text.Json;
using Honua.Sdk.Abstractions.Features;
using Honua.Sdk.Abstractions.Http;
using Honua.Sdk.Geometry;
using Honua.Sdk.OgcFeatures.Models;

namespace Honua.Sdk.OgcFeatures;

public sealed partial class HonuaOgcFeaturesClient
{
    private const int ServerMaximumIdCount = 1000;

    /// <summary>Executes a provider-neutral feature query against an OGC API Features collection.</summary>
    public async Task<FeatureQueryResult> QueryAsync(
        FeatureQueryRequest request, CancellationToken cancellationToken = default)
    {
        var (collectionId, query) = BuildOgcQuery(request);
        if (SplitLongIdList(request, collectionId, query).Length > 1)
        {
            return await QueryPagesAsync(request with { Limit = request.RowsPerPage(), MaxPages = null }, cancellationToken)
                .CollectRowsAsync(ProviderName, cancellationToken)
                .ConfigureAwait(false);
        }

        var response = await GetItemsAsync(collectionId, query, cancellationToken).ConfigureAwait(false);
        return ToFeatureQueryResult(response, request);
    }

    /// <summary>Streams provider-neutral query result pages from an OGC API Features collection.</summary>
    public IAsyncEnumerable<FeatureQueryResult> QueryPagesAsync(
        FeatureQueryRequest request, CancellationToken cancellationToken = default)
        => ReadQueryPagesAsync(request, cancellationToken).TakeRequestedAsync(request, cancellationToken);

    private async IAsyncEnumerable<FeatureQueryResult> ReadQueryPagesAsync(
        FeatureQueryRequest request, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var (collectionId, query) = BuildOgcQuery(request);
        var parts = SplitLongIdList(request, collectionId, query);
        if (parts.Length > 1)
        {
            await foreach (var page in LongIdList.ReadPartsAsync(request, parts, ReadQueryPagesAsync, cancellationToken).ConfigureAwait(false))
            {
                yield return page;
            }

            yield break;
        }

        await foreach (var page in GetItemsPagesAsync(collectionId, query, cancellationToken).ConfigureAwait(false))
        {
            yield return ToFeatureQueryResult(page, request);
        }
    }

    private FeatureQueryRequest[] SplitLongIdList(
        FeatureQueryRequest request, string collectionId, OgcItemsParams query)
    {
        if (query.Ids is not { Count: > 0 } ids)
        {
            return [request];
        }

        var address = CreateItemsUri(collectionId, query with { Ids = null, Limit = ServerMaximumIdCount });
        var addressLength = address.OriginalString.Length + (address.IsAbsoluteUri ? 0 : _http.BaseAddress?.OriginalString.Length ?? 0);
        return LongIdList.Split(ids, IdListLimit.ForAddress(ServerMaximumIdCount, addressLength))
            .Select(part => request with
            {
                FeatureIds = part,
                Ids = null,
                PageSize = Math.Min(request.PageSize ?? part.Count, part.Count),
            })
            .ToArray();
    }

    private static (string CollectionId, OgcItemsParams Query) BuildOgcQuery(FeatureQueryRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        EnsureSupportedFilterLanguage(request.FilterLanguage);
        EnsureSupportedSharedQueryModes(request);

        if (string.IsNullOrWhiteSpace(request.Source.CollectionId))
        {
            throw new ArgumentException("A collection ID is required for OGC API Features queries.", nameof(request));
        }

        var query = new OgcItemsParams
        {
            Limit = request.RowsPerPage(),
            Offset = request.Offset,
            Bbox = request.Bbox is null
                ? null
                : [request.Bbox.MinX, request.Bbox.MinY, request.Bbox.MaxX, request.Bbox.MaxY],
            BboxCrs = CrsRequestText.ToLongitudeFirstOgcUri(request.Bbox?.Crs),
            Crs = CrsRequestText.ToOgcUriOfEitherOrder(request.OutputCrs),
            Filter = request.Filter,
            FilterLang = !string.IsNullOrWhiteSpace(request.Filter) &&
                request.FilterLanguage == FeatureFilterLanguage.Cql2Text
                    ? "cql2-text"
                    : null,
            Datetime = BuildOgcDatetime(request.TimeFilter),
            Ids = BuildIds(request),
            Properties = request.Fields is { Count: > 0 } ? string.Join(",", request.Fields) : null,
            Sortby = request.OrderBy,
        };

        return (request.Source.CollectionId, query);
    }

    private static void EnsureSupportedFilterLanguage(FeatureFilterLanguage language)
    {
        if (language is not FeatureFilterLanguage.ProviderDefault and not FeatureFilterLanguage.Cql2Text)
        {
            throw new NotSupportedException("OGC API Features queries support provider-default or CQL2 text filters.");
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
                "OGC API Features shared queries do not support distinct, count-only, IDs-only, or extent-only modes yet.");
        }

        if (request.OutStatistics is { Count: > 0 } ||
            request.GroupBy is { Count: > 0 } ||
            !string.IsNullOrWhiteSpace(request.Having))
        {
            throw new NotSupportedException(
                "OGC API Features shared queries do not support provider-neutral statistics, group-by, or having clauses yet.");
        }

        if (request.SpatialFilter is not null)
        {
            throw new NotSupportedException(
                "OGC API Features shared queries do not support explicit geometry spatial filters yet. Use Bbox for envelope filters.");
        }

        if (request.TimeFilter?.Relation is FeatureTimeRelation.AfterStartWithinEnd or FeatureTimeRelation.Within)
        {
            throw new NotSupportedException(
                "OGC API Features shared time filters support only provider-default or overlap datetime intervals.");
        }
    }

    private static string? BuildOgcDatetime(FeatureTimeFilter? timeFilter)
    {
        if (timeFilter is null)
        {
            return null;
        }

        if (timeFilter.End is not { } end)
        {
            return timeFilter.Start.ToString("O", CultureInfo.InvariantCulture);
        }

        if (end < timeFilter.Start)
        {
            throw new ArgumentException("Feature query time filter end must be greater than or equal to start.", nameof(timeFilter));
        }

        return string.Create(
            CultureInfo.InvariantCulture,
            $"{timeFilter.Start:O}/{end:O}");
    }

    private static List<string>? BuildIds(FeatureQueryRequest request)
    {
        if (request.FeatureIds is { Count: > 0 })
        {
            return request.FeatureIds.Distinct().ToList();
        }

        return request.SelectsNoRows()
            ? []
            : request.Ids?.Distinct().Select(id => id.ToString(CultureInfo.InvariantCulture)).ToList();
    }

    private FeatureQueryResult ToFeatureQueryResult(OgcFeatureCollection response, FeatureQueryRequest request)
    {
        var isNorthFirst = IsNorthFirst(response.Crs);
        Func<JsonElement, JsonElement> readGeometry = isNorthFirst ? GeoJsonAxisOrder.WithSwappedAxes : static geometry => geometry.Clone();
        var features = response.Features?.Select(feature => ToFeatureRecord(feature, request, readGeometry)).ToList() ?? [];
        if (!CrsName.TryParse(response.Crs, out _) && IsNorthFirst(CrsRequestText.ToOgcUriOfEitherOrder(request.OutputCrs)) && features.Exists(static row => row.Geometry is not null))
        {
            throw HonuaResponseReader.Default.Invalid(
                $"The server did not name a known coordinate reference system for the geometry requested in '{request.OutputCrs}', so its axis order is not known.");
        }

        return new FeatureQueryResult
        {
            ProviderName = ProviderName,
            Features = features,
            NumberMatched = response.NumberMatched,
            NumberReturned = response.NumberReturned ?? features.Count,
            Crs = isNorthFirst ? CrsRequestText.Read(response.Crs)?.CrsText : response.Crs,
            HasMoreResults = response.Links?.Any(link =>
                string.Equals(link.Rel, "next", StringComparison.OrdinalIgnoreCase)) ?? false,
        };
    }

    private static bool IsNorthFirst(string? crs) => CrsName.TryParse(crs, out var name) && name.IsNorthFirst;

    private static FeatureRecord ToFeatureRecord(
        OgcFeature feature, FeatureQueryRequest request, Func<JsonElement, JsonElement> readGeometry)
    {
        return new FeatureRecord
        {
            Id = feature.Id.HasValue ? JsonElementToString(feature.Id.Value) : null,
            Attributes = feature.Properties?.ToDictionary(
                kvp => kvp.Key,
                kvp => kvp.Value.Clone()) ?? new Dictionary<string, JsonElement>(),
            Geometry = request.IncludeGeometry is not false && feature.Geometry is { } geometry ? readGeometry(geometry) : null,
        };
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
