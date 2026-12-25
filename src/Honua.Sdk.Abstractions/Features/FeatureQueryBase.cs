// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Abstractions.Http;

namespace Honua.Sdk.Abstractions.Features;

/// <summary>Shared query criteria for provider-neutral feature queries.</summary>
public abstract record FeatureQueryBase
{
    /// <summary>Filter language. Provider default uses the wrapped client's native default.</summary>
    public FeatureFilterLanguage FilterLanguage { get; init; } = FeatureFilterLanguage.ProviderDefault;

    /// <summary>Feature identifiers for providers with string IDs. An empty list selects no rows.</summary>
    public IReadOnlyList<string>? FeatureIds { get; init; }

    /// <summary>Numeric feature identifiers to filter by. An empty list selects no rows.</summary>
    public IReadOnlyList<long>? Ids { get; init; }

    /// <summary>Fields/properties to include in the response.</summary>
    public IReadOnlyList<string>? Fields { get; init; }

    /// <summary>Whether to include geometry in the response.</summary>
    public bool? IncludeGeometry { get; init; }

    /// <summary>Zero-based offset of the first returned record.</summary>
    public int? Offset { get; init; }

    /// <summary>Maximum number of records to return in total, across all pages.</summary>
    public int? Limit { get; init; }

    /// <summary>Maximum number of records to request in one page.</summary>
    public int? PageSize
    {
        get;
        init => field = PagingArguments.RequirePositive(value, nameof(PageSize));
    }

    /// <summary>Number of pages to read at most. When more remain, the last page reports <see cref="FeatureQueryResult.HasMoreResults"/>.</summary>
    public int? MaxPages
    {
        get;
        init => field = PagingArguments.RequirePositive(value, nameof(MaxPages));
    }

    /// <summary>Provider-native order-by expression.</summary>
    public string? OrderBy { get; init; }

    /// <summary>Whether to request distinct rows only when the provider supports it.</summary>
    public bool? ReturnDistinct { get; init; }

    /// <summary>Whether to request only the total matching count.</summary>
    public bool? ReturnCountOnly { get; init; }

    /// <summary>Whether to request only matching object or feature IDs.</summary>
    public bool? ReturnIdsOnly { get; init; }

    /// <summary>Whether to request only the matching feature extent.</summary>
    public bool? ReturnExtentOnly { get; init; }

    /// <summary>Optional time instant or interval filter.</summary>
    public FeatureTimeFilter? TimeFilter { get; init; }

    /// <summary>Aggregate statistics to compute when the provider supports statistics queries.</summary>
    public IReadOnlyList<FeatureQueryStatistic>? OutStatistics { get; init; }

    /// <summary>Fields to group statistics by when the provider supports grouped statistics.</summary>
    public IReadOnlyList<string>? GroupBy { get; init; }

    /// <summary>Provider-native having expression for grouped statistics.</summary>
    public string? Having { get; init; }

    /// <summary>Optional bounding box spatial filter.</summary>
    public FeatureBoundingBox? Bbox { get; init; }

    /// <summary>Optional explicit geometry spatial filter.</summary>
    public FeatureSpatialFilter? SpatialFilter { get; init; }

    /// <summary>Optional output coordinate reference system identifier. <see cref="FeatureQueryResult.Crs"/> states what the server returned.</summary>
    public string? OutputCrs { get; init; }

    /// <summary>Name of the version to read, or null for the default version. A provider without versions refuses a name.</summary>
    public string? VersionName { get; init; }

    internal void ThrowIfVersion(string queries)
    {
        if (VersionName is not null)
        {
            throw new NotSupportedException(
                $"{queries} always read the default version. Query the GeoServices FeatureServer to read version '{VersionName}'.");
        }
    }
}
