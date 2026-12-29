// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Text.Json;
using System.Text.Json.Serialization;

namespace Honua.Sdk.OgcFeatures.SensorThings.Models;

/// <summary>STA v1.1 service document listing available entity sets.</summary>
public sealed record StaServiceDocument
{
    /// <summary>Entity sets exposed by the service.</summary>
    [JsonPropertyName("value")]
    public IReadOnlyList<StaEntitySetLink> Value { get; init; } = [];

    /// <summary>Service settings and declared conformance requirements.</summary>
    [JsonPropertyName("serverSettings")]
    public StaServerSettings? ServerSettings { get; init; }
}

/// <summary>Named entity-set entry in the STA service document.</summary>
public sealed record StaEntitySetLink
{
    /// <summary>Entity-set name.</summary>
    [JsonPropertyName("name")]
    public string Name { get; init; } = string.Empty;

    /// <summary>Public URL of the entity set.</summary>
    [JsonPropertyName("url")]
    public Uri? Url { get; init; }
}

/// <summary>Server settings advertised in the STA service document.</summary>
public sealed record StaServerSettings
{
    /// <summary>Conformance requirement URIs declared by the server.</summary>
    [JsonPropertyName("conformance")]
    public IReadOnlyList<string> Conformance { get; init; } = [];
}

/// <summary>STA v1.1 entity-collection page envelope.</summary>
public sealed record StaEntitySet<T>
{
    /// <summary>Total matching entity count when <c>$count=true</c>.</summary>
    [JsonPropertyName("@iot.count")]
    public long? Count { get; init; }

    /// <summary>Entities returned in this page.</summary>
    [JsonPropertyName("value")]
    public IReadOnlyList<T> Value { get; init; } = [];

    /// <summary>Absolute URL to the next page of results when present.</summary>
    [JsonPropertyName("@iot.nextLink")]
    public string? NextLink { get; init; }
}

/// <summary>STA v1.1 <c>Thing</c> entity.</summary>
public sealed record StaThing
{
    /// <summary>Entity identifier (<c>@iot.id</c>).</summary>
    [JsonPropertyName("@iot.id")]
    public long IotId { get; init; }

    /// <summary>Canonical self link (<c>@iot.selfLink</c>).</summary>
    [JsonPropertyName("@iot.selfLink")]
    public string IotSelfLink { get; init; } = string.Empty;

    /// <summary>Thing name.</summary>
    [JsonPropertyName("name")]
    public string Name { get; init; } = string.Empty;

    /// <summary>Thing description.</summary>
    [JsonPropertyName("description")]
    public string Description { get; init; } = string.Empty;

    /// <summary>Optional free-form JSON properties object.</summary>
    [JsonPropertyName("properties")]
    public JsonElement? Properties { get; init; }

    /// <summary>Navigation link to related Datastreams.</summary>
    [JsonPropertyName("Datastreams@iot.navigationLink")]
    public string? DatastreamsNavigationLink { get; init; }
}

/// <summary>STA v1.1 <c>Sensor</c> entity.</summary>
public sealed record StaSensor
{
    /// <summary>Entity identifier (<c>@iot.id</c>).</summary>
    [JsonPropertyName("@iot.id")]
    public long IotId { get; init; }

    /// <summary>Canonical self link (<c>@iot.selfLink</c>).</summary>
    [JsonPropertyName("@iot.selfLink")]
    public string IotSelfLink { get; init; } = string.Empty;

    /// <summary>Sensor name.</summary>
    [JsonPropertyName("name")]
    public string Name { get; init; } = string.Empty;

    /// <summary>Sensor description.</summary>
    [JsonPropertyName("description")]
    public string Description { get; init; } = string.Empty;

    /// <summary>Encoding type of <see cref="Metadata"/>.</summary>
    [JsonPropertyName("encodingType")]
    public string EncodingType { get; init; } = string.Empty;

    /// <summary>Sensor metadata JSON value (string URI or inline JSON object).</summary>
    [JsonPropertyName("metadata")]
    public JsonElement Metadata { get; init; }

    /// <summary>Navigation link to related Datastreams.</summary>
    [JsonPropertyName("Datastreams@iot.navigationLink")]
    public string? DatastreamsNavigationLink { get; init; }
}

/// <summary>STA v1.1 <c>ObservedProperty</c> entity.</summary>
public sealed record StaObservedProperty
{
    /// <summary>Entity identifier (<c>@iot.id</c>).</summary>
    [JsonPropertyName("@iot.id")]
    public long IotId { get; init; }

    /// <summary>Canonical self link (<c>@iot.selfLink</c>).</summary>
    [JsonPropertyName("@iot.selfLink")]
    public string IotSelfLink { get; init; } = string.Empty;

    /// <summary>Observed property name.</summary>
    [JsonPropertyName("name")]
    public string Name { get; init; } = string.Empty;

    /// <summary>Definition URI of the phenomenon.</summary>
    [JsonPropertyName("definition")]
    public string Definition { get; init; } = string.Empty;

    /// <summary>Observed property description.</summary>
    [JsonPropertyName("description")]
    public string Description { get; init; } = string.Empty;

    /// <summary>Navigation link to related Datastreams.</summary>
    [JsonPropertyName("Datastreams@iot.navigationLink")]
    public string? DatastreamsNavigationLink { get; init; }
}

/// <summary>STA v1.1 unit-of-measurement metadata.</summary>
public sealed record StaUnitOfMeasurement
{
    /// <summary>Display name of the unit.</summary>
    [JsonPropertyName("name")]
    public string? Name { get; init; }

    /// <summary>Unit symbol.</summary>
    [JsonPropertyName("symbol")]
    public string? Symbol { get; init; }

    /// <summary>Unit definition URI.</summary>
    [JsonPropertyName("definition")]
    public string? Definition { get; init; }
}

/// <summary>STA v1.1 <c>Datastream</c> entity.</summary>
public sealed record StaDatastream
{
    /// <summary>Entity identifier (<c>@iot.id</c>).</summary>
    [JsonPropertyName("@iot.id")]
    public long IotId { get; init; }

    /// <summary>Canonical self link (<c>@iot.selfLink</c>).</summary>
    [JsonPropertyName("@iot.selfLink")]
    public string IotSelfLink { get; init; } = string.Empty;

    /// <summary>Datastream name.</summary>
    [JsonPropertyName("name")]
    public string Name { get; init; } = string.Empty;

    /// <summary>Datastream description.</summary>
    [JsonPropertyName("description")]
    public string Description { get; init; } = string.Empty;

    /// <summary>Observation type URI.</summary>
    [JsonPropertyName("observationType")]
    public string ObservationType { get; init; } = string.Empty;

    /// <summary>Unit of measurement for observation results.</summary>
    [JsonPropertyName("unitOfMeasurement")]
    public StaUnitOfMeasurement? UnitOfMeasurement { get; init; }

    /// <summary>Optional ISO-8601 phenomenon time interval.</summary>
    [JsonPropertyName("phenomenonTime")]
    public string? PhenomenonTime { get; init; }

    /// <summary>Navigation link to related Observations.</summary>
    [JsonPropertyName("Observations@iot.navigationLink")]
    public string? ObservationsNavigationLink { get; init; }

    /// <summary>Navigation link to the parent Thing.</summary>
    [JsonPropertyName("Thing@iot.navigationLink")]
    public string? ThingNavigationLink { get; init; }

    /// <summary>Navigation link to the Sensor.</summary>
    [JsonPropertyName("Sensor@iot.navigationLink")]
    public string? SensorNavigationLink { get; init; }

    /// <summary>Navigation link to the ObservedProperty.</summary>
    [JsonPropertyName("ObservedProperty@iot.navigationLink")]
    public string? ObservedPropertyNavigationLink { get; init; }
}

/// <summary>STA v1.1 <c>Observation</c> entity.</summary>
public sealed record StaObservation
{
    /// <summary>Entity identifier (<c>@iot.id</c>).</summary>
    [JsonPropertyName("@iot.id")]
    public long IotId { get; init; }

    /// <summary>Canonical self link (<c>@iot.selfLink</c>).</summary>
    [JsonPropertyName("@iot.selfLink")]
    public string IotSelfLink { get; init; } = string.Empty;

    /// <summary>ISO-8601 phenomenon timestamp.</summary>
    [JsonPropertyName("phenomenonTime")]
    public string PhenomenonTime { get; init; } = string.Empty;

    /// <summary>Optional ISO-8601 result generation timestamp.</summary>
    [JsonPropertyName("resultTime")]
    public string? ResultTime { get; init; }

    /// <summary>Measurement result value.</summary>
    [JsonPropertyName("result")]
    public JsonElement Result { get; init; }

    /// <summary>Navigation link to the owning Datastream.</summary>
    [JsonPropertyName("Datastream@iot.navigationLink")]
    public string? DatastreamNavigationLink { get; init; }
}

/// <summary>OData-style system query options for STA v1.1 collection requests.</summary>
public sealed record StaQueryOptions
{
    /// <summary>Optional <c>$filter</c> expression.</summary>
    public string? Filter { get; init; }

    /// <summary>Optional <c>$orderby</c> expression.</summary>
    public string? OrderBy { get; init; }

    /// <summary>Optional <c>$select</c> field list.</summary>
    public string? Select { get; init; }

    /// <summary>Optional <c>$expand</c> navigation property list.</summary>
    public string? Expand { get; init; }

    /// <summary>Optional <c>$top</c> page size limit (non-negative).</summary>
    public int? Top { get; init; }

    /// <summary>Optional <c>$skip</c> row offset (non-negative).</summary>
    public int? Skip { get; init; }

    /// <summary>Optional <c>$count</c> flag requesting total matching count.</summary>
    public bool? Count { get; init; }
}
