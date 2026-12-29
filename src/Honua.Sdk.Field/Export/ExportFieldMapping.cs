// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

namespace Honua.Sdk.Field.Export;

/// <summary>Maps a form field identifier or fixed record column to an exported column header.</summary>
public sealed record ExportColumn(string Source, string? Header = null)
{
    /// <summary>The column header written for this column.</summary>
    public string ResolvedHeader => string.IsNullOrEmpty(Header) ? Source : Header;

    /// <summary>Whether the source is always the record's own column, even when the form has a field of the same name.</summary>
    public bool IsRecordColumn { get; init; }
}

/// <summary>Defines an ordered set of mapped columns for tabular record export.</summary>
public sealed record ExportFieldMapping(IReadOnlyList<ExportColumn> Columns)
{
    /// <summary>Fixed record metadata columns selectable as mapping sources.</summary>
    public static IReadOnlyList<string> FixedSources { get; } =
        ["record_id", "status", "latitude", "longitude"];

    /// <summary>Builds a field mapping from ordered source and header pairs.</summary>
    public static ExportFieldMapping Of(params (string Source, string Header)[] columns)
    {
        ArgumentNullException.ThrowIfNull(columns);
        return new ExportFieldMapping(columns.Select(c => new ExportColumn(c.Source, c.Header)).ToList());
    }
}
