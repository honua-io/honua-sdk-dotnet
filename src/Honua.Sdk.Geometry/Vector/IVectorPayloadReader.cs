// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

namespace Honua.Sdk.Geometry.Vector;

/// <summary>
/// Reads a vector payload into typed feature records and NetTopologySuite geometries.
/// </summary>
public interface IVectorPayloadReader
{
    /// <summary>The vector format handled by this reader.</summary>
    VectorPayloadFormat Format { get; }

    /// <summary>
    /// Reads a vector payload stream.
    /// </summary>
    Task<VectorPayloadFeatureSet> ReadAsync(
        Stream stream,
        VectorPayloadReadOptions? options = null,
        CancellationToken cancellationToken = default);
}
