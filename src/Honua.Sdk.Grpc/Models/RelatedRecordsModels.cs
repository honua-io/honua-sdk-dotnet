// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.ComponentModel;

namespace Honua.Sdk.Grpc.Models;

/// <summary>Request parameters for querying related records along a declared layer relationship.</summary>
public sealed record QueryRelatedRecordsRequest
{
    private IReadOnlyList<long>? _ids;
    private IReadOnlyList<string>? _fields;
    private bool _includeGeometry;
    private SpatialReference? _outputCrs;

    /// <summary>Service identifier.</summary>
    public required string ServiceId { get; init; }

    /// <summary>Origin layer identifier.</summary>
    public required int LayerId { get; init; }

    /// <summary>Declared relationship identifier on the origin layer.</summary>
    public required int RelationshipId { get; init; }

    /// <summary>Distinct origin feature identifiers to follow.</summary>
    public IReadOnlyList<long>? Ids
    {
        get => _ids;
        init => _ids = value;
    }

    /// <summary>Legacy alias for <see cref="Ids"/>.</summary>
    [Obsolete("Use Ids instead.")]
    [EditorBrowsable(EditorBrowsableState.Never)]
    public IReadOnlyList<long>? ObjectIds
    {
        get => _ids;
        init => _ids = value;
    }

    /// <summary>Destination layer fields to include.</summary>
    public IReadOnlyList<string>? Fields
    {
        get => _fields;
        init => _fields = value;
    }

    /// <summary>Legacy alias for <see cref="Fields"/>.</summary>
    [Obsolete("Use Fields instead.")]
    [EditorBrowsable(EditorBrowsableState.Never)]
    public IReadOnlyList<string>? OutFields
    {
        get => _fields;
        init => _fields = value;
    }

    /// <summary>Optional SQL-like destination filter.</summary>
    public string? Where { get; init; }

    /// <summary>Whether to return destination feature geometries.</summary>
    public bool IncludeGeometry
    {
        get => _includeGeometry;
        init => _includeGeometry = value;
    }

    /// <summary>Legacy alias for <see cref="IncludeGeometry"/>.</summary>
    [Obsolete("Use IncludeGeometry instead.")]
    [EditorBrowsable(EditorBrowsableState.Never)]
    public bool ReturnGeometry
    {
        get => _includeGeometry;
        init => _includeGeometry = value;
    }

    /// <summary>Optional output coordinate reference system for destination geometries.</summary>
    public SpatialReference? OutputCrs
    {
        get => _outputCrs;
        init => _outputCrs = value;
    }

    /// <summary>Legacy alias for <see cref="OutputCrs"/>.</summary>
    [Obsolete("Use OutputCrs instead.")]
    [EditorBrowsable(EditorBrowsableState.Never)]
    public SpatialReference? OutSr
    {
        get => _outputCrs;
        init => _outputCrs = value;
    }

    /// <summary>Maximum total destination rows in this page; zero uses the server default.</summary>
    public int PageSize { get; init; }

    /// <summary>Opaque continuation token from a preceding response.</summary>
    public string PageToken { get; init; } = string.Empty;
}

/// <summary>Group of destination features attributed to one origin object ID.</summary>
public sealed class RelatedRecordGroup
{
    /// <summary>Origin feature object ID.</summary>
    public long ObjectId { get; init; }

    /// <summary>Related destination features for this origin.</summary>
    public IReadOnlyList<Feature> Features { get; init; } = [];
}

/// <summary>Response page from a related-records query.</summary>
public sealed class QueryRelatedRecordsResponse
{
    /// <summary>Destination related layer identifier.</summary>
    public int RelatedLayerId { get; init; }

    /// <summary>Destination object ID field name.</summary>
    public string ObjectIdFieldName { get; init; } = string.Empty;

    /// <summary>Destination geometry type.</summary>
    public GeometryType GeometryType { get; init; }

    /// <summary>Destination spatial reference.</summary>
    public SpatialReference? SpatialReference { get; init; }

    /// <summary>Destination field definitions.</summary>
    public IReadOnlyList<FieldDefinition> Fields { get; init; } = [];

    /// <summary>Related record groups keyed by origin object ID.</summary>
    public IReadOnlyList<RelatedRecordGroup> Groups { get; init; } = [];

    /// <summary>Opaque continuation token, empty when all requested origins are exhausted.</summary>
    public string NextPageToken { get; init; } = string.Empty;

    /// <summary>Destination global ID field name when available.</summary>
    public string GlobalIdFieldName { get; init; } = string.Empty;
}
