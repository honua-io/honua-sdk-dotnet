// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using NetTopologySuite;
using NetTopologySuite.Geometries;

namespace Honua.Sdk.Geometry.Vector.Internal;

internal static class VectorPayloadSelection
{
    private static readonly Comparer<object?> NullsLast = Comparer<object?>.Create(static (left, right) => (left, right) switch
    {
        (null, null) => 0,
        (null, _) => 1,
        (_, null) => -1,
        _ => ColumnValue.Compare(left, right),
    });

    public static VectorPayloadFeatureSet ApplyQuery(
        this VectorPayloadFeatureSet rows, VectorPayloadQuery? query, FileColumns? columns = null)
    {
        if (query is null || (rows.Features.Count == 0 && columns is null))
        {
            return rows;
        }

        var fileColumns = columns ?? FileColumns.Of(rows.Features);
        var selected = Order(rows.Features.Where(Filter(query, fileColumns, CrsOf(rows))).ToArray(), query.OrderBy, fileColumns);
        var returned = selected.Skip(query.Offset).Take(query.Limit ?? int.MaxValue).ToArray();
        return rows with
        {
            Features = returned,
            NumberMatched = rows.HasMoreResults ? null : selected.Count,
            NumberReturned = returned.Length,
            HasMoreResults = rows.HasMoreResults || query.Offset + (long)returned.Length < selected.Count,
        };
    }

    public static Func<VectorPayloadFeature, bool> Filter(VectorPayloadQuery query, FileColumns columns, string? crs)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(query.Offset);
        ArgumentOutOfRangeException.ThrowIfNegative(query.Limit ?? 0, nameof(query.Limit));

        var filters = new List<Func<VectorPayloadFeature, bool>>();
        if (!string.IsNullOrWhiteSpace(query.Where))
        {
            var condition = SqlConditionParser.Parse(query.Where, columns);
            filters.Add(row => condition(row) is true);
        }

        if (query.Bounds is { } bounds)
        {
            var areas = Turns(bounds, crs).Select(NtsGeometryServices.Instance.CreateGeometryFactory().ToGeometry).ToArray();
            filters.Add(row => row.Geometry is { } shape &&
                Array.Exists(areas, area => area.EnvelopeInternal.Intersects(shape.EnvelopeInternal) && area.Intersects(shape)));
        }

        if (query.TimeFrom is not null || query.TimeTo is not null)
        {
            filters.Add(FilterByTime(query, columns));
        }

        return row => filters.TrueForAll(accepts => accepts(row));
    }

    // GeoJSON without a CRS holds longitude and latitude.
    private static string? CrsOf(VectorPayloadFeatureSet rows)
        => rows.Crs ?? (rows.Format == VectorPayloadFormat.GeoJson ? CrsName.Crs84Uri : null);

    // The extent of a set across the antimeridian continues past the end of the world, but its positions do not.
    private static IEnumerable<Envelope> Turns(Envelope bounds, string? crs)
    {
        yield return bounds;
        if (!HonuaSpatialReference.TryParse(crs, out var reference) || WorldEdge.Of(reference) is not { } edge)
        {
            yield break;
        }

        if (bounds.MaxX > edge)
        {
            yield return new Envelope(bounds.MinX - (2 * edge), bounds.MaxX - (2 * edge), bounds.MinY, bounds.MaxY);
        }

        if (bounds.MinX < -edge)
        {
            yield return new Envelope(bounds.MinX + (2 * edge), bounds.MaxX + (2 * edge), bounds.MinY, bounds.MaxY);
        }
    }

    private static Func<VectorPayloadFeature, bool> FilterByTime(VectorPayloadQuery query, FileColumns columns)
    {
        var timeOf = columns.Reader(query.TimeField
            ?? throw new ArgumentException("TimeFrom and TimeTo need TimeField, the column that holds the time.", nameof(query)));
        var from = query.TimeFrom ?? DateTimeOffset.MinValue;
        var to = query.TimeTo ?? DateTimeOffset.MaxValue;
        return row => timeOf(row) is { } value && ColumnValue.ReadTime(value) is var time && time >= from && time <= to;
    }

    private static IReadOnlyList<VectorPayloadFeature> Order(
        IReadOnlyList<VectorPayloadFeature> rows, string? orderBy, FileColumns columns)
    {
        if (string.IsNullOrWhiteSpace(orderBy))
        {
            return rows;
        }

        var tokens = new SqlTokens(orderBy);
        var ordered = rows.OrderBy(static _ => 0);
        do
        {
            var valueOf = columns.Reader(tokens.ExpectColumn());
            if (tokens.TryTakeWord("DESC"))
            {
                ordered = ordered.ThenByDescending(row => valueOf(row), NullsLast);
            }
            else
            {
                tokens.TryTakeWord("ASC");
                ordered = ordered.ThenBy(row => valueOf(row), NullsLast);
            }
        }
        while (tokens.TryTakeSymbol(","));

        tokens.ExpectEnd();
        try
        {
            return ordered.ToArray();
        }
        catch (InvalidOperationException failure) when (failure.InnerException is ArgumentException cause)
        {
            throw new ArgumentException($"The rows cannot be ordered by '{orderBy}'. {cause.Message}", nameof(orderBy), failure);
        }
    }
}
