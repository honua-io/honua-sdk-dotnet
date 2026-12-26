// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Text.Json;
using System.Text.Json.Serialization;

namespace Honua.Sdk.OgcFeatures.SensorThings.Models;

/// <summary>Reference to an existing or inline-created STA v1.1 entity.</summary>
public sealed record StaEntityReference
{
    /// <summary>Referenced entity identifier (<c>@iot.id</c>).</summary>
    [JsonPropertyName("@iot.id")]
    public long IotId { get; init; }

    /// <summary>Optional name for inline entity creation.</summary>
    [JsonPropertyName("name")]
    public string? Name { get; init; }

    /// <summary>Optional description for inline entity creation.</summary>
    [JsonPropertyName("description")]
    public string? Description { get; init; }
}

/// <summary>Request payload for creating a single STA v1.1 observation.</summary>
public sealed record StaObservationCreate
{
    /// <summary>Optional ISO-8601 phenomenon timestamp (defaults server-side to now).</summary>
    [JsonPropertyName("phenomenonTime")]
    public string? PhenomenonTime { get; init; }

    /// <summary>Optional ISO-8601 result timestamp.</summary>
    [JsonPropertyName("resultTime")]
    public string? ResultTime { get; init; }

    /// <summary>Observation measurement result value.</summary>
    [JsonPropertyName("result")]
    public required JsonElement Result { get; init; }

    /// <summary>Optional ISO-8601 valid time interval.</summary>
    [JsonPropertyName("validTime")]
    public string? ValidTime { get; init; }

    /// <summary>Optional result quality JSON value.</summary>
    [JsonPropertyName("resultQuality")]
    public JsonElement? ResultQuality { get; init; }

    /// <summary>Optional observation parameters JSON value.</summary>
    [JsonPropertyName("parameters")]
    public JsonElement? Parameters { get; init; }

    /// <summary>Owning Datastream reference (required when posting to <c>/Observations</c>).</summary>
    [JsonPropertyName("Datastream")]
    public StaEntityReference? Datastream { get; init; }

    /// <summary>Optional FeatureOfInterest reference.</summary>
    [JsonPropertyName("FeatureOfInterest")]
    public StaEntityReference? FeatureOfInterest { get; init; }
}

/// <summary>Bulk observation ingestion envelope posted to <c>/sta/v1.1/Observations</c>.</summary>
public sealed record StaObservationBulkCreate
{
    /// <summary>Observations to ingest in order.</summary>
    [JsonPropertyName("value")]
    public required IReadOnlyList<StaObservationCreate> Value { get; init; }
}

/// <summary>Result returned from bulk observation ingestion.</summary>
public sealed record StaObservationBulkResult
{
    /// <summary>Total number of persisted observations.</summary>
    [JsonPropertyName("@iot.count")]
    public long Count { get; init; }

    /// <summary>Assigned observation identifiers in input order.</summary>
    [JsonPropertyName("value")]
    public IReadOnlyList<long> Value { get; init; } = [];
}

/// <summary>Request payload for creating a STA v1.1 Datastream.</summary>
public sealed record StaDatastreamCreate
{
    /// <summary>Datastream name.</summary>
    [JsonPropertyName("name")]
    public required string Name { get; init; }

    /// <summary>Datastream description.</summary>
    [JsonPropertyName("description")]
    public required string Description { get; init; }

    /// <summary>Optional free-form properties object.</summary>
    [JsonPropertyName("properties")]
    public JsonElement? Properties { get; init; }

    /// <summary>Optional observation type URI.</summary>
    [JsonPropertyName("observationType")]
    public string? ObservationType { get; init; }

    /// <summary>Unit of measurement for observation results.</summary>
    [JsonPropertyName("unitOfMeasurement")]
    public required StaUnitOfMeasurement UnitOfMeasurement { get; init; }

    /// <summary>Optional GeoJSON observed area geometry.</summary>
    [JsonPropertyName("observedArea")]
    public JsonElement? ObservedArea { get; init; }

    /// <summary>Related Thing reference.</summary>
    [JsonPropertyName("Thing")]
    public required StaEntityReference Thing { get; init; }

    /// <summary>Related Sensor reference.</summary>
    [JsonPropertyName("Sensor")]
    public required StaEntityReference Sensor { get; init; }

    /// <summary>Related ObservedProperty reference.</summary>
    [JsonPropertyName("ObservedProperty")]
    public required StaEntityReference ObservedProperty { get; init; }
}
