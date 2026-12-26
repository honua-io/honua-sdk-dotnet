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

    /// <summary>Streams all <c>Things</c> pages by following same-origin <c>@iot.nextLink</c> links.</summary>
    IAsyncEnumerable<StaThing> EnumerateThingsAsync(StaQueryOptions? query = null, CancellationToken cancellationToken = default);

    /// <summary>Streams all <c>Sensors</c> pages by following same-origin <c>@iot.nextLink</c> links.</summary>
    IAsyncEnumerable<StaSensor> EnumerateSensorsAsync(StaQueryOptions? query = null, CancellationToken cancellationToken = default);

    /// <summary>Streams all <c>ObservedProperties</c> pages by following same-origin <c>@iot.nextLink</c> links.</summary>
    IAsyncEnumerable<StaObservedProperty> EnumerateObservedPropertiesAsync(StaQueryOptions? query = null, CancellationToken cancellationToken = default);

    /// <summary>Streams all <c>Datastreams</c> pages by following same-origin <c>@iot.nextLink</c> links.</summary>
    IAsyncEnumerable<StaDatastream> EnumerateDatastreamsAsync(StaQueryOptions? query = null, CancellationToken cancellationToken = default);

    /// <summary>Streams all <c>Observations</c> pages by following same-origin <c>@iot.nextLink</c> links.</summary>
    IAsyncEnumerable<StaObservation> EnumerateObservationsAsync(StaQueryOptions? query = null, CancellationToken cancellationToken = default);

    /// <summary>Streams all <c>Observations</c> of a <c>Datastream</c> by following same-origin <c>@iot.nextLink</c> links.</summary>
    IAsyncEnumerable<StaObservation> EnumerateDatastreamObservationsAsync(long datastreamId, StaQueryOptions? query = null, CancellationToken cancellationToken = default);

    /// <summary>Ingests a single observation via <c>POST /sta/v1.1/Observations</c>.</summary>
    Task<StaObservation> CreateObservationAsync(StaObservationCreate observation, CancellationToken cancellationToken = default);

    /// <summary>Ingests multiple observations in a single request via <c>POST /sta/v1.1/Observations</c>.</summary>
    Task<StaObservationBulkResult> CreateObservationsBulkAsync(StaObservationBulkCreate request, CancellationToken cancellationToken = default);

    /// <summary>Ingests a single observation into a Datastream via <c>POST /sta/v1.1/Datastreams({id})/Observations</c>.</summary>
    Task<StaObservation> CreateDatastreamObservationAsync(long datastreamId, StaObservationCreate observation, CancellationToken cancellationToken = default);

    /// <summary>Creates a Datastream via <c>POST /sta/v1.1/Datastreams</c>.</summary>
    Task<StaDatastream> CreateDatastreamAsync(StaDatastreamCreate datastream, CancellationToken cancellationToken = default);
}
