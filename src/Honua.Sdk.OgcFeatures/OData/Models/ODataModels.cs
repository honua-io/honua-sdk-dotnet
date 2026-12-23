// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Net;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Honua.Sdk.OgcFeatures.OData.Models;

/// <summary>Identifies a single entity within an OData entity set by its key predicate.</summary>
public sealed record ODataEntityKey
{
    /// <summary>Initializes a new <see cref="ODataEntityKey"/>.</summary>
    public ODataEntityKey(string entitySet, string keyPredicate)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(entitySet);
        ArgumentException.ThrowIfNullOrWhiteSpace(keyPredicate);
        EntitySet = entitySet;
        KeyPredicate = keyPredicate;
    }

    /// <summary>Entity set path segment, such as <c>Features</c> or <c>Layers(0)/Features</c>.</summary>
    public string EntitySet { get; }

    /// <summary>OData key predicate placed inside parentheses, such as <c>42</c> or <c>LayerId=0,ObjectId=42</c>.</summary>
    public string KeyPredicate { get; }

    /// <summary>Creates a canonical Honua feature entity key targeting <c>Features(LayerId=...,ObjectId=...)</c>.</summary>
    public static ODataEntityKey ForFeature(int layerId, long objectId)
        => new("Features", string.Format(CultureInfo.InvariantCulture, "LayerId={0},ObjectId={1}", layerId, objectId));

    /// <summary>Creates an entity key for a named entity set with composite key-value pairs.</summary>
    public static ODataEntityKey ForComposite(string entitySet, params (string Name, string Value)[] keys)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(entitySet);
        ArgumentNullException.ThrowIfNull(keys);
        if (keys.Length == 0)
        {
            throw new ArgumentException("At least one key pair is required.", nameof(keys));
        }

        var parts = new string[keys.Length];
        for (var i = 0; i < keys.Length; i++)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(keys[i].Name);
            ArgumentException.ThrowIfNullOrWhiteSpace(keys[i].Value);
            parts[i] = $"{keys[i].Name}={keys[i].Value}";
        }

        return new ODataEntityKey(entitySet, string.Join(',', parts));
    }
}

/// <summary>OData v4 system and custom query options.</summary>
public sealed record ODataQueryOptions
{
    /// <summary>List of properties to project via <c>$select</c>.</summary>
    public IReadOnlyList<string>? Select { get; init; }

    /// <summary>Boolean filter expression sent via <c>$filter</c>.</summary>
    public string? Filter { get; init; }

    /// <summary>Object ids of the features to select, together with <see cref="Filter"/>. An empty list selects nothing, and a long list is read in several requests.</summary>
    public IReadOnlyList<long>? ObjectIds { get; init; }

    /// <summary>Ordering clauses sent via <c>$orderby</c>.</summary>
    public IReadOnlyList<string>? OrderBy { get; init; }

    /// <summary>Maximum number of items requested via <c>$top</c>.</summary>
    public int? Top { get; init; }

    /// <summary>Number of items to skip via <c>$skip</c>.</summary>
    public int? Skip { get; init; }

    /// <summary>Whether to include <c>$count=true</c> in the query.</summary>
    public bool? Count { get; init; }

    /// <summary>Opaque server-driven paging cursor sent via <c>$skiptoken</c>.</summary>
    public string? SkipToken { get; init; }

    /// <summary>Change-tracking cursor sent via <c>$deltatoken</c>.</summary>
    public string? DeltaToken { get; init; }

    /// <summary>Related entities to expand via <c>$expand</c>.</summary>
    public IReadOnlyList<string>? Expand { get; init; }

    /// <summary>Free-text search expression sent via <c>$search</c>.</summary>
    public string? Search { get; init; }

    /// <summary>Aggregation or transformation pipeline sent via <c>$apply</c>.</summary>
    public string? Apply { get; init; }

    /// <summary>Computed property expression sent via <c>$compute</c>.</summary>
    public string? Compute { get; init; }

    /// <summary>Whether to send <c>Prefer: odata.track-changes</c> to initiate delta tracking.</summary>
    public bool TrackChanges { get; init; }

    /// <summary>Coordinate reference system that the geometry must have. OData cannot convert geometry, so a read throws when the server returns another system.</summary>
    public string? OutputCrs { get; init; }

    /// <summary>Additional query parameters appended verbatim.</summary>
    public IReadOnlyDictionary<string, string>? ExtraParameters { get; init; }
}

/// <summary>HTTP conditional and preference headers for OData write operations.</summary>
public sealed record ODataWriteOptions
{
    /// <summary>Value for the <c>If-Match</c> precondition header (for example an ETag or <c>*</c>).</summary>
    public string? IfMatch { get; init; }

    /// <summary>Value for the <c>If-None-Match</c> precondition header.</summary>
    public string? IfNoneMatch { get; init; }

    /// <summary>Optional value for the HTTP <c>Prefer</c> header.</summary>
    public string? Prefer { get; init; }
}

/// <summary>Payload and header options for creating, replacing, or patching an OData entity.</summary>
public sealed record ODataEntityWriteRequest
{
    /// <summary>JSON object representing the entity or partial patch payload.</summary>
    public required JsonElement Payload { get; init; }

    /// <summary>Optional HTTP precondition and preference headers.</summary>
    public ODataWriteOptions? Options { get; init; }
}

/// <summary>OData v4 service document describing exposed entity sets.</summary>
public sealed record ODataServiceDocument
{
    /// <summary>The <c>@odata.context</c> metadata URL.</summary>
    public string? Context { get; init; }

    /// <summary>Entity sets advertised by the service.</summary>
    public IReadOnlyList<ODataEntitySetInfo> EntitySets { get; init; } = [];
}

/// <summary>Single entity set entry in an OData v4 service document.</summary>
public sealed record ODataEntitySetInfo
{
    /// <summary>Entity set display name.</summary>
    [JsonPropertyName("name")]
    public string Name { get; init; } = string.Empty;

    /// <summary>Resource kind, such as <c>EntitySet</c>.</summary>
    [JsonPropertyName("kind")]
    public string? Kind { get; init; }

    /// <summary>Relative URL segment for the entity set.</summary>
    [SuppressMessage("Design", "CA1056:URI-like properties should not be strings", Justification = "OData service document wire field is a relative path string.")]
    [JsonPropertyName("url")]
    public string Url { get; init; } = string.Empty;
}

/// <summary>Single page of entities returned by an OData v4 collection query.</summary>
public sealed record ODataEntityPage
{
    /// <summary>The <c>@odata.context</c> metadata URL, when present.</summary>
    public string? Context { get; init; }

    /// <summary>Total matching row count from <c>@odata.count</c>, when requested.</summary>
    public long? Count { get; init; }

    /// <summary>Continuation link from <c>@odata.nextLink</c>, when more pages exist.</summary>
    public Uri? NextLink { get; init; }

    /// <summary>Whether matching rows remain after this page, including when <see cref="ODataQueryOptions.Top"/> ended the read.</summary>
    public bool HasMoreResults { get; init; }

    /// <summary>Delta tracking link from <c>@odata.deltaLink</c>, when change tracking is active.</summary>
    public Uri? DeltaLink { get; init; }

    /// <summary>Coordinate reference system that every geometry on this page names, such as <c>EPSG:3857</c>, or null when they name none or differ.</summary>
    public string? Crs { get; init; }

    /// <summary>Entities returned in the current page.</summary>
    public IReadOnlyList<JsonElement> Entities { get; init; } = [];
}

/// <summary>Tombstone entry representing a deleted or filter-exited entity in an OData delta response.</summary>
public sealed record ODataRemovedEntity
{
    /// <summary>Entity identifier from <c>@odata.id</c>, when present.</summary>
    public string? Id { get; init; }

    /// <summary>Removal reason from <c>@removed.reason</c>, such as <c>deleted</c> or <c>changed</c>.</summary>
    public string? Reason { get; init; }

    /// <summary>Raw JSON object containing key properties and annotations for the removed entity.</summary>
    public JsonElement Raw { get; init; }
}

/// <summary>Page returned from an OData v4 delta change-tracking request.</summary>
public sealed record ODataDeltaPage
{
    /// <summary>The <c>@odata.context</c> metadata URL, when present.</summary>
    public string? Context { get; init; }

    /// <summary>Continuation link from <c>@odata.nextLink</c>, when additional delta pages follow.</summary>
    public Uri? NextLink { get; init; }

    /// <summary>Terminal cursor from <c>@odata.deltaLink</c> to poll for subsequent changes.</summary>
    public Uri? DeltaLink { get; init; }

    /// <summary>Coordinate reference system that every geometry on this page names, such as <c>EPSG:3857</c>, or null when they name none or differ.</summary>
    public string? Crs { get; init; }

    /// <summary>Added or updated entities in the delta page.</summary>
    public IReadOnlyList<JsonElement> Entities { get; init; } = [];

    /// <summary>Entities deleted or excluded from the tracked query filter.</summary>
    public IReadOnlyList<ODataRemovedEntity> RemovedEntities { get; init; } = [];
}

/// <summary>Response envelope for single-entity OData reads and mutations.</summary>
public sealed record ODataEntityResult
{
    /// <summary>HTTP status code returned by the server.</summary>
    public HttpStatusCode StatusCode { get; init; }

    /// <summary>Entity ETag header value, when present.</summary>
    public string? ETag { get; init; }

    /// <summary>Entity location URI from the <c>Location</c> or <c>OData-EntityId</c> header, when present.</summary>
    public Uri? Location { get; init; }

    /// <summary>Coordinate reference system that the geometry of the entity names, or null when it names none.</summary>
    public string? Crs { get; init; }

    /// <summary>Deserialized entity JSON payload, or <c>null</c> for <c>204 No Content</c> responses.</summary>
    public JsonElement? Entity { get; init; }
}
