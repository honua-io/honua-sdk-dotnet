// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

namespace Honua.Sdk.Field.Export;

/// <summary>Something captured that the export format could not hold unchanged.</summary>
public sealed record ExportWarning(string? RecordId, string? FieldId, string Message);

/// <summary>Rows of one repeatable section, exported as a CSV table keyed to the record by <c>record_id</c>.</summary>
public sealed record ExportChildTable(string SectionId, string Content);

/// <summary>Records exported to a text format.</summary>
public sealed record RecordTextExport(string Content, IReadOnlyList<ExportWarning> Warnings)
{
    /// <summary>One CSV table per repeatable section; empty for formats that nest repeat rows in the content.</summary>
    public IReadOnlyList<ExportChildTable> ChildTables { get; init; } = [];
}

/// <summary>Records exported to a binary format.</summary>
public sealed record RecordBinaryExport(ReadOnlyMemory<byte> Content, IReadOnlyList<ExportWarning> Warnings);
