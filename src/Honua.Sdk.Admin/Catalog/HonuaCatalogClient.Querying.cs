// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Collections.ObjectModel;

namespace Honua.Sdk.Admin.Catalog;

public sealed partial class HonuaCatalogClient
{
    private static CatalogSearchResult ApplySearchQuery(
        IReadOnlyList<CatalogItem> items,
        CatalogQueryOptions options)
    {
        var filtered = FilterAndSortItems(items, options).ToList();
        var totalCount = filtered.Count;
        var paged = PageItems(filtered, options).ToList().AsReadOnly();
        var nextOffset = options.Limit.HasValue && options.Offset.GetValueOrDefault() + options.Limit.Value < totalCount
            ? options.Offset.GetValueOrDefault() + options.Limit.Value
            : (int?)null;

        return new CatalogSearchResult
        {
            Items = paged,
            TotalCount = totalCount,
            Offset = options.Offset.GetValueOrDefault(),
            NextOffset = nextOffset
        };
    }

    private static ReadOnlyCollection<T> ApplyDetailQuery<T>(
        IReadOnlyList<T> values,
        CatalogQueryOptions options,
        Func<T, CatalogItem> toItem,
        Func<CatalogItem, T> fromItem)
    {
        var selected = FilterAndSortItems(values.Select(toItem), options)
            .Select(fromItem);

        return PageItems(selected, options).ToList().AsReadOnly();
    }

    private static IEnumerable<CatalogItem> FilterAndSortItems(
        IEnumerable<CatalogItem> items,
        CatalogQueryOptions options)
    {
        var filtered = items.Where(item => MatchesFilters(item, options));
        return options.SortBy switch
        {
            CatalogSortBy.Kind => Sort(filtered, item => item.Kind.ToString(), options.SortDirection),
            CatalogSortBy.ServiceName => Sort(filtered, item => item.ServiceName ?? string.Empty, options.SortDirection),
            CatalogSortBy.CreatedAt => Sort(filtered, item => item.CreatedAt, options.SortDirection),
            CatalogSortBy.UpdatedAt => Sort(filtered, item => item.UpdatedAt, options.SortDirection),
            _ => Sort(filtered, item => item.Name, options.SortDirection)
        };
    }

    private static IEnumerable<T> Sort<T, TKey>(
        IEnumerable<T> values,
        Func<T, TKey> keySelector,
        CatalogSortDirection direction)
        => direction == CatalogSortDirection.Descending
            ? values.OrderByDescending(keySelector)
            : values.OrderBy(keySelector);

    private static IEnumerable<T> PageItems<T>(IEnumerable<T> items, CatalogQueryOptions options)
    {
        var paged = items.Skip(options.Offset.GetValueOrDefault());
        return options.Limit.HasValue ? paged.Take(options.Limit.Value) : paged;
    }

    private static bool MatchesFilters(CatalogItem item, CatalogQueryOptions options)
    {
        if (options.Kinds is { Count: > 0 } && !options.Kinds.Contains(item.Kind))
        {
            return false;
        }

        if (!MatchesQuery(item, options.Query))
        {
            return false;
        }

        if (!MatchesAny(item.ServiceTypes, options.ServiceTypes))
        {
            return false;
        }

        if (!MatchesAll(item.Tags, options.Tags))
        {
            return false;
        }

        if (!string.IsNullOrWhiteSpace(options.Owner) &&
            !string.Equals(item.Owner, options.Owner, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        if (!string.IsNullOrWhiteSpace(options.Namespace) &&
            !string.Equals(item.Namespace, options.Namespace, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        if (options.GeometryTypes is { Count: > 0 } &&
            !ContainsValue(options.GeometryTypes.Select(NormalizeGeometryType), item.GeometryType))
        {
            return false;
        }

        return MatchesAll(item.Capabilities, options.Capabilities);
    }

    private static bool MatchesQuery(CatalogItem item, string? query)
    {
        if (string.IsNullOrWhiteSpace(query))
        {
            return true;
        }

        var haystack = new[]
        {
            item.Id,
            item.Name,
            item.Description,
            item.ServiceName,
            item.Namespace,
            item.Owner,
            item.GeometryType
        }.Concat(item.Tags).Concat(item.ServiceTypes).Concat(item.Capabilities);

        return haystack.Any(value => value?.Contains(query, StringComparison.OrdinalIgnoreCase) == true);
    }

    private static bool MatchesAny(IReadOnlyList<string> actual, IReadOnlyList<string>? filters)
        => filters is null or { Count: 0 } ||
           filters.Any(filter => actual.Any(value => string.Equals(value, filter, StringComparison.OrdinalIgnoreCase)));

    private static bool MatchesAll(IReadOnlyList<string> actual, IReadOnlyList<string>? filters)
        => filters is null or { Count: 0 } ||
           filters.All(filter => actual.Any(value => string.Equals(value, filter, StringComparison.OrdinalIgnoreCase)));

    private static bool ContainsValue(IEnumerable<string?> values, string? candidate)
        => !string.IsNullOrWhiteSpace(candidate) &&
           values.Any(value => string.Equals(value, candidate, StringComparison.OrdinalIgnoreCase));

    private static bool IncludesKind(CatalogQueryOptions options, CatalogItemKind kind)
        => options.Kinds is null or { Count: 0 }
            ? kind is CatalogItemKind.Service or CatalogItemKind.Layer
            : options.Kinds.Contains(kind);

    private static bool CanPageLayersFromSummaries(CatalogQueryOptions options)
        => options.Limit.HasValue &&
           HasOnlyKind(options, CatalogItemKind.Layer) &&
           string.IsNullOrWhiteSpace(options.Query) &&
           IsEmpty(options.Tags) &&
           string.IsNullOrWhiteSpace(options.Owner) &&
           string.IsNullOrWhiteSpace(options.Namespace) &&
           IsEmpty(options.GeometryTypes) &&
           IsEmpty(options.Capabilities) &&
           options.SortBy is CatalogSortBy.Kind or CatalogSortBy.ServiceName;

    private static bool RequiresServiceMetadata(CatalogQueryOptions options)
        => !IsEmpty(options.Tags) ||
           !string.IsNullOrWhiteSpace(options.Owner) ||
           !string.IsNullOrWhiteSpace(options.Namespace) ||
           options.SortBy is CatalogSortBy.CreatedAt or CatalogSortBy.UpdatedAt;

    private static bool HasOnlyKind(CatalogQueryOptions options, CatalogItemKind kind)
        => options.Kinds is { Count: 1 } && options.Kinds[0] == kind;

    private static bool IsEmpty<T>(IReadOnlyList<T>? values) => values is null or { Count: 0 };

    private static IEnumerable<CatalogService> EnumerateServicesForLayerSummaryPage(
        CatalogServiceLoadResult serviceLoad,
        CatalogQueryOptions options)
        => options is { SortBy: CatalogSortBy.ServiceName, SortDirection: CatalogSortDirection.Descending }
            ? serviceLoad.Services.Reverse()
            : serviceLoad.Services;

    private static CatalogQueryOptions NormalizeOptions(CatalogQueryOptions? options)
    {
        var normalized = options ?? new CatalogQueryOptions();
        if (normalized.Offset is < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(options), "Catalog query offset cannot be negative.");
        }

        if (normalized.Limit is < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(options), "Catalog query limit cannot be negative.");
        }

        return normalized;
    }

    private static CatalogQueryOptions WithoutKindFilter(CatalogQueryOptions options)
        => options.Kinds is null ? options : options with { Kinds = null };
}
