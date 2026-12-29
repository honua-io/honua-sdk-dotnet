// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Text;
using Honua.Sdk.Geometry.Vector;
using NetTopologySuite.Geometries;

namespace Honua.Sdk.Geometry.Tests.Vector;

public sealed class VectorPayloadQueryTests
{
    private const string Trees = """
        {"type":"FeatureCollection","features":[
        {"type":"Feature","id":1,"geometry":{"type":"Point","coordinates":[1,1]},"properties":{"kind":"oak","size":9223372036854775807,"cost":0.1,"seen":"2026-01-01T00:00:00Z","note":null}},
        {"type":"Feature","id":2,"geometry":{"type":"Point","coordinates":[2,2]},"properties":{"kind":"ash","size":9223372036854775806,"cost":2.5,"seen":"2026-01-02T00:00:00Z","note":"it's old"}},
        {"type":"Feature","id":3,"geometry":{"type":"Point","coordinates":[3,3]},"properties":{"kind":"oak","size":-5,"cost":null,"seen":"2026-01-03T00:00:00Z","note":"100% new"}},
        {"type":"Feature","id":4,"geometry":null,"properties":{"kind":"elm","size":0,"cost":7,"seen":null,"note":""}},
        {"type":"Feature","id":5,"geometry":{"type":"LineString","coordinates":[[0,4],[4,8]]},"properties":{"kind":"Oak","size":10,"cost":2.5,"seen":"2026-01-02T14:00:00+14:00","note":"x"}}
        ]}
        """;

    [Theory]
    [InlineData("kind = 'oak'", "1,3")]
    [InlineData("KIND <> 'oak'", "2,4,5")]
    [InlineData("\"kind\" != 'oak' and size >= 0", "2,4,5")]
    [InlineData("size = 9223372036854775807", "1")]
    [InlineData("size > 9223372036854775805", "1,2")]
    [InlineData("size < -4.5", "3")]
    [InlineData("cost = 0.1", "1")]
    [InlineData("cost IS NULL", "3")]
    [InlineData("cost IS NOT NULL AND NOT cost = 2.5", "1,4")]
    [InlineData("NOT cost = 2.5", "1,4")]
    [InlineData("cost <> NULL", "")]
    [InlineData("kind IN ('elm', 'ash')", "2,4")]
    [InlineData("kind NOT IN ('elm', 'ash')", "1,3,5")]
    [InlineData("cost NOT IN (7, NULL)", "")]
    [InlineData("size BETWEEN -5 AND 10", "3,4,5")]
    [InlineData("size NOT BETWEEN -5 AND 10", "1,2")]
    [InlineData("note LIKE '100%new'", "3")]
    [InlineData("note NOT LIKE '%'", "")]
    [InlineData("kind LIKE '_ak'", "1,3,5")]
    [InlineData("note = 'it''s old'", "2")]
    [InlineData("kind = 'elm' OR kind = 'oak' AND size < 0", "3,4")]
    [InlineData("(kind = 'elm' OR kind = 'oak') AND size < 0", "3")]
    [InlineData("seen = TIMESTAMP '2026-01-02T00:00:00Z'", "2,5")]
    [InlineData("seen >= DATE '2026-01-03'", "3")]
    public void Where_SelectsTheRowsThatSqlSelects(string where, string ids)
        => Assert.Equal(ids, IdsOf(Read(new VectorPayloadQuery { Where = where })));

    [Theory]
    [InlineData("height > 3", "no column 'height'")]
    [InlineData("kind = ", "the end")]
    [InlineData("kind = 'oak' kind", "'kind' at position 14")]
    [InlineData("upper(kind) = 'OAK'", "'upper' at position 1")]
    [InlineData("size + 1 = 2", "'+' at position 6")]
    [InlineData("kind", "the end")]
    [InlineData("kind = 'oak", "'''")]
    [InlineData("kind = 5", "cannot be compared")]
    [InlineData("size LIKE '1%'", "needs a text value")]
    public void Where_ThatCannotBeApplied_Throws(string where, string reason)
        => Assert.Contains(
            reason,
            Assert.ThrowsAny<ArgumentException>(() => Read(new VectorPayloadQuery { Where = where })).Message,
            StringComparison.Ordinal);

    [Fact]
    public void Where_NestedTooDeep_ThrowsInsteadOfExhaustingTheStack()
    {
        var where = new string('(', 100_000) + "size = 1" + new string(')', 100_000);

        Assert.Throws<ArgumentException>(() => Read(new VectorPayloadQuery { Where = where }));
    }

    [Theory]
    [InlineData("kind, size DESC", "5,2,4,1,3")]
    [InlineData("cost", "1,2,5,4,3")]
    [InlineData("cost DESC, size asc", "3,4,5,2,1")]
    public void OrderBy_OrdersByValueWithNullsAsTheLargest(string orderBy, string ids)
        => Assert.Equal(ids, IdsOf(Read(new VectorPayloadQuery { OrderBy = orderBy })));

    [Fact]
    public void Bounds_ComparesTheShapeAndNotOnlyItsExtent()
    {
        Assert.Equal("2,3", IdsOf(Read(new VectorPayloadQuery { Bounds = new Envelope(2, 3, 2, 3) })));
        Assert.Equal("", IdsOf(Read(new VectorPayloadQuery { Bounds = new Envelope(3, 4, 4, 5) })));
        Assert.Equal("5", IdsOf(Read(new VectorPayloadQuery { Bounds = new Envelope(2, 3, 6, 7) })));
    }

    [Fact]
    public void Times_AreInclusiveAndCompareInstants()
    {
        var day = new DateTimeOffset(2026, 1, 2, 0, 0, 0, TimeSpan.Zero);

        Assert.Equal("2,5", IdsOf(Read(new VectorPayloadQuery { TimeField = "seen", TimeFrom = day, TimeTo = day })));
        Assert.Equal("1,2,5", IdsOf(Read(new VectorPayloadQuery { TimeField = "seen", TimeTo = day })));
        Assert.Throws<ArgumentException>(() => Read(new VectorPayloadQuery { TimeFrom = day }));
        Assert.Throws<ArgumentException>(() => Read(new VectorPayloadQuery { TimeField = "size", TimeFrom = day }));
    }

    [Fact]
    public void OffsetAndLimit_ReportWhatRemains()
    {
        var page = Read(new VectorPayloadQuery { Where = "size >= 0", OrderBy = "size", Offset = 1, Limit = 2 });

        Assert.Equal("5,2", IdsOf(page));
        Assert.Equal((4L, 2, true), (page.NumberMatched, page.NumberReturned, page.HasMoreResults));
        Assert.False(Read(new VectorPayloadQuery { Where = "size >= 0", Offset = 2, Limit = 2 }).HasMoreResults);
    }

    [Theory]
    [InlineData(-1, null)]
    [InlineData(0, -1)]
    public void NegativeOffsetOrLimit_Throws(int offset, int? limit)
        => Assert.Throws<ArgumentOutOfRangeException>(() => Read(new VectorPayloadQuery { Offset = offset, Limit = limit }));

    [Fact]
    public void OrderBy_ColumnOfMixedTypes_SaysWhichValuesCannotBeCompared()
    {
        const string rows = """{"type":"FeatureCollection","features":[{"type":"Feature","properties":{"v":1}},{"type":"Feature","properties":{"v":"a"}}]}""";

        var error = Assert.Throws<ArgumentException>(() => ReadGeoJson(rows, new VectorPayloadQuery { OrderBy = "v" }));

        Assert.Contains("cannot be compared", error.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("_", 1)]
    [InlineData("__", 0)]
    [InlineData("%", 1)]
    public void Like_UnderscoreMatchesOneCharacterOutsideTheBasicPlane(string pattern, int matches)
    {
        const string rows = """{"type":"FeatureCollection","features":[{"type":"Feature","properties":{"v":"\ud83c\udf33"}}]}""";

        Assert.Equal(matches, ReadGeoJson(rows, new VectorPayloadQuery { Where = $"v LIKE '{pattern}'" }).Features.Count);
    }

    [Theory]
    [InlineData("points.fgb")]
    [InlineData("none.parquet")]
    public async Task FileReaders_ApplyTheQuery(string name)
    {
        var query = new VectorPayloadQuery { Where = "count >= 1 AND name <> 'place-1'", OrderBy = "count DESC" };

        var rows = await ReadFileAsync(name, query);

        Assert.Equal("place-2", Assert.Single(rows.Features).Attributes["name"].GetString());
        Assert.Equal(1, rows.NumberMatched);
        Assert.Empty((await ReadFileAsync(name, new VectorPayloadQuery { Bounds = new Envelope(0, 1, 0, 1) })).Features);
        await Assert.ThrowsAsync<ArgumentException>(() => ReadFileAsync(name, new VectorPayloadQuery { Where = "missing = 1" }));
    }

    [Theory]
    [InlineData("seen > '2026-01-01T00:00:00Z'", null, "1,3,4,5")]
    [InlineData("seen >= '2026-01-01 04:00:00'", null, "5")]
    [InlineData("seen = '2026-01-01T02:00:00.2+02:00'", null, "4")]
    [InlineData("seen < DATE '2026-01-01'", null, "")]
    [InlineData(null, "seen", "2,4,3,1,5")]
    [InlineData(null, "seen DESC", "5,1,3,4,2")]
    [InlineData("extent.xmin > -160", "extent.xmin", "3,1")]
    [InlineData("extent.xmin IS NULL", null, "2,4")]
    [InlineData("place.floor IS NULL OR place.floor = 2", null, "3,4")]
    [InlineData("entry.floor >= 3", null, "4,5")]
    public async Task GeoParquet_ComparesTimesAndReadsColumnsInsideAGroup(string? where, string? orderBy, string visits)
    {
        foreach (var name in new[] { "visits-pages-1.parquet", "visits-pages-2.parquet" })
        {
            var rows = await ReadFileAsync(name, new VectorPayloadQuery { Where = where, OrderBy = orderBy });

            Assert.Equal(visits, string.Join(',', rows.Features.Select(row => row.Attributes["visit"].GetInt32())));
        }
    }

    [Fact]
    public async Task GeoParquet_ColumnInsideAGroup_IsNotFoundByItsLastNameAlone()
    {
        var error = await Assert.ThrowsAsync<ArgumentException>(
            () => ReadFileAsync("visits-pages-1.parquet", new VectorPayloadQuery { Where = "xmin > -158" }));

        Assert.Contains("extent.xmin", error.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("inspected > '2024-02-28T23:59:59Z'", null, "2024-02-29,9999-12-31")]
    [InlineData("inspected IS NOT NULL", "inspected DESC", "9999-12-31,2024-02-29,1969-12-31,0001-01-01")]
    public async Task GeoParquet_ComparesDatesAsTimes(string where, string? orderBy, string dates)
    {
        var rows = await ReadFileAsync("dates.parquet", new VectorPayloadQuery { Where = where, OrderBy = orderBy });

        Assert.Equal(dates, string.Join(',', rows.Features.Select(row => row.Attributes["inspected"].GetString())));
    }

    [Fact]
    public async Task GeoParquet_GeometryThatIsNotWkb_IsRefused()
    {
        var file = await File.ReadAllBytesAsync(CorpusFile.Get("dates.parquet").FullPath);
        var encoding = file.AsSpan().LastIndexOf("\"WKB\""u8);
        "\"XYZ\""u8.CopyTo(file.AsSpan(encoding));

        var refused = await Assert.ThrowsAsync<NotSupportedException>(
            () => VectorPayloadReaders.ReadAsync(new MemoryStream(file), VectorPayloadFormat.GeoParquet));

        Assert.Contains("'XYZ'", refused.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("small = 123.45", 1)]
    [InlineData("small < 0", 1)]
    [InlineData("medium > 123456789012345.677", 1)]
    [InlineData("large = 0", 1)]
    [InlineData("whole IS NULL", 1)]
    [InlineData("small > 200", 1)]
    public async Task GeoParquet_Decimal_IsComparedByItsScaledValue(string where, int rows)
    {
        foreach (var file in new[] { "decimal-widths-integer.parquet", "decimal-widths-fixed.parquet" })
        {
            Assert.Equal(rows, (await ReadFileAsync(file, new VectorPayloadQuery { Where = where })).Features.Count);
        }
    }

    [Fact]
    public async Task GeoParquet_DecimalWithMoreDigitsThanCanBeCompared_IsRefused()
        => await Assert.ThrowsAsync<NotSupportedException>(
            () => ReadFileAsync("decimal-widths-fixed.parquet", new VectorPayloadQuery { Where = "wide > 1" }));

    [Fact]
    public void Where_KeepsTheDigitsOfVerySmallNumbers()
    {
        using var document = System.Text.Json.JsonDocument.Parse(
            """{"type":"FeatureCollection","features":[{"type":"Feature","id":1,"geometry":null,"properties":{"rate":1.23456789012e-20}}]}""");
        VectorPayloadFeatureSet Select(string where) => GeoJsonVectorPayloadReader.Instance.Read(
            document.RootElement, new VectorPayloadReadOptions { Query = new VectorPayloadQuery { Where = where } });

        Assert.Empty(Select("rate = 1.23456789099e-20").Features);
        Assert.Single(Select("rate = 1.23456789012e-20").Features);
    }

    [Fact]
    public async Task FlatGeobufStream_AppliesTheFilterAndRefusesAnOrder()
    {
        Assert.Equal(["place-2"], await StreamNamesAsync(new VectorPayloadQuery { Where = "count > 1" }));
        Assert.Equal(["place-1"], await StreamNamesAsync(new VectorPayloadQuery { Offset = 1 }));
        Assert.Equal(["place-2"], await StreamNamesAsync(new VectorPayloadQuery { Limit = 1 }));
        await Assert.ThrowsAsync<NotSupportedException>(() => StreamNamesAsync(new VectorPayloadQuery { OrderBy = "count" }));
    }

    private static async Task<string[]> StreamNamesAsync(VectorPayloadQuery query)
    {
        await using var stream = File.OpenRead(CorpusFile.Get("points.fgb").FullPath);
        return await FlatGeobufVectorPayloadReader.ReadStreamingAsync(stream, new VectorPayloadReadOptions { Query = query })
            .Select(row => row.Attributes["name"].GetString()!)
            .ToArrayAsync();
    }

    private static async Task<VectorPayloadFeatureSet> ReadFileAsync(string name, VectorPayloadQuery query)
    {
        await using var stream = File.OpenRead(CorpusFile.Get(name).FullPath);
        var format = name.EndsWith(".fgb", StringComparison.Ordinal) ? VectorPayloadFormat.FlatGeobuf : VectorPayloadFormat.GeoParquet;
        return await VectorPayloadReaders.ReadAsync(stream, format, new VectorPayloadReadOptions { Query = query });
    }

    private static VectorPayloadFeatureSet Read(VectorPayloadQuery query) => ReadGeoJson(Trees, query);

    private static VectorPayloadFeatureSet ReadGeoJson(string rows, VectorPayloadQuery query)
    {
        using var document = System.Text.Json.JsonDocument.Parse(Encoding.UTF8.GetBytes(rows));
        return GeoJsonVectorPayloadReader.Instance.Read(document.RootElement, new VectorPayloadReadOptions { Query = query });
    }

    private static string IdsOf(VectorPayloadFeatureSet rows) => string.Join(',', rows.Features.Select(row => row.Id));
}
