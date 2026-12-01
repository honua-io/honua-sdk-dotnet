// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

namespace Honua.Sdk.Geometry.Vector.Internal;

internal sealed record ParquetColumnChunkMeta(
    string ColumnName,
    int PhysicalType,
    int Codec,
    long NumValues,
    long TotalCompressedSize,
    long DataPageOffset,
    long? DictionaryPageOffset);

internal sealed record ParquetRowGroupMeta(
    long NumRows,
    IReadOnlyList<ParquetColumnChunkMeta> Columns);

internal sealed record ParsedParquetFooter(
    GeoParquetFileMetadata Metadata,
    IReadOnlyList<ParquetRowGroupMeta> RowGroups);

internal readonly record struct ParquetPageHeaderInfo(
    int PageType,
    int UncompressedSize,
    int CompressedSize,
    int NumValues,
    int Encoding,
    int DefLevelsByteLen,
    int RepLevelsByteLen,
    int HeaderLength)
{
    internal bool IsCompressed { get; init; } = true;
}
