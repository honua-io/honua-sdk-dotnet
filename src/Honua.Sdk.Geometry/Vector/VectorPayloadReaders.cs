// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

namespace Honua.Sdk.Geometry.Vector;

/// <summary>
/// Factory and convenience methods for shared vector payload readers.
/// </summary>
public static class VectorPayloadReaders
{
    /// <summary>
    /// Gets a reader for a supported vector payload format.
    /// </summary>
    public static IVectorPayloadReader ForFormat(VectorPayloadFormat format) => format switch
    {
        VectorPayloadFormat.GeoServicesJson => GeoServicesJsonVectorPayloadReader.Instance,
        VectorPayloadFormat.GeoJson => GeoJsonVectorPayloadReader.Instance,
        VectorPayloadFormat.Gml => GmlVectorPayloadReader.Instance,
        VectorPayloadFormat.FlatGeobuf => FlatGeobufVectorPayloadReader.Instance,
        VectorPayloadFormat.GeoParquet => GeoParquetVectorPayloadReader.Instance,
        _ => throw new NotSupportedException($"Vector payload format '{format}' is not supported.")
    };

    /// <summary>
    /// Reads a vector payload stream with the reader selected by format.
    /// </summary>
    public static Task<VectorPayloadFeatureSet> ReadAsync(
        Stream stream,
        VectorPayloadFormat format,
        VectorPayloadReadOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        return ForFormat(format).ReadAsync(stream, options, cancellationToken);
    }
}
