// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.OgcFeatures.SensorThings.Models;

namespace Honua.Sdk.OgcFeatures.SensorThings;

/// <summary>AOT-safe client contract for OGC SensorThings API v1.1 read endpoints.</summary>
public interface IHonuaSensorThingsClient
{
    /// <summary>Retrieves the STA v1.1 service document.</summary>
    Task<StaServiceDocument> GetServiceDocumentAsync(CancellationToken cancellationToken = default);

    /// <summary>Lists <c>Things</c> entities.</summary>
    Task<StaEntitySet<StaThing>> GetThingsAsync(StaQueryOptions? query = null, CancellationToken cancellationToken = default);

    /// <summary>Retrieves a single <c>Thing</c> entity by id.</summary>
    Task<StaThing> GetThingAsync(long id, CancellationToken cancellationToken = default);

    /// <summary>Lists <c>Sensors</c> entities.</summary>
    Task<StaEntitySet<StaSensor>> GetSensorsAsync(StaQueryOptions? query = null, CancellationToken cancellationToken = default);

    /// <summary>Retrieves a single <c>Sensor</c> entity by id.</summary>
    Task<StaSensor> GetSensorAsync(long id, CancellationToken cancellationToken = default);

    /// <summary>Lists <c>ObservedProperties</c> entities.</summary>
    Task<StaEntitySet<StaObservedProperty>> GetObservedPropertiesAsync(StaQueryOptions? query = null, CancellationToken cancellationToken = default);

    /// <summary>Retrieves a single <c>ObservedProperty</c> entity by id.</summary>
    Task<StaObservedProperty> GetObservedPropertyAsync(long id, CancellationToken cancellationToken = default);

    /// <summary>Lists <c>Datastreams</c> entities.</summary>
    Task<StaEntitySet<StaDatastream>> GetDatastreamsAsync(StaQueryOptions? query = null, CancellationToken cancellationToken = default);

    /// <summary>Retrieves a single <c>Datastream</c> entity by id.</summary>
    Task<StaDatastream> GetDatastreamAsync(long id, CancellationToken cancellationToken = default);

    /// <summary>Lists <c>Observations</c> entities.</summary>
    Task<StaEntitySet<StaObservation>> GetObservationsAsync(StaQueryOptions? query = null, CancellationToken cancellationToken = default);

    /// <summary>Retrieves a single <c>Observation</c> entity by id.</summary>
    Task<StaObservation> GetObservationAsync(long id, CancellationToken cancellationToken = default);

    /// <summary>Lists <c>Observations</c> belonging to a specific <c>Datastream</c>.</summary>
    Task<StaEntitySet<StaObservation>> GetDatastreamObservationsAsync(long datastreamId, StaQueryOptions? query = null, CancellationToken cancellationToken = default);
}
