// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Text.Json;
using Honua.Sdk.Geometry.Vector;
using Honua.Sdk.Testing;
using NetTopologySuite.Geometries;
using NetTopologySuite.IO;

namespace Honua.Sdk.Geometry.Tests.Vector;

public sealed class FormatCorpusVectorTests
{
    private static readonly string[] SourceIdentifierColumns = ["fid", "gml_id"];

    private static readonly string[] FilesThatMayBeRefused = ["snappy.parquet", "zstd.parquet", "decimal-fixed.parquet"];

    private static readonly Dictionary<string, (string Issue, string Symptom)> KnownGaps = new()
    {
        ["gml3-ogc-url.gml"] = ("#775", "Actual:   21.26"),
        ["gml3-application-members.gml"] = ("#776", "Actual:   0"),
        ["gml3-curve.gml"] = ("NET-056 (tracked by #781)", "returned no geometry"),
        ["gml3-curved-surface.gml"] = ("NET-056 (tracked by #781)", "Actual:   29"),
        ["gml3-nil.gml"] = ("NET-056 (tracked by #781)", "Null 'name' was read as String"),
        ["curves.fgb"] = ("NET-056 (tracked by #781)", "returned no geometry"),
        ["custom-crs.parquet"] = ("NET-054 (tracked by #781)", "CRS custom was read as EPSG:4326"),
        ["undefined-crs.parquet"] = ("NET-054 (tracked by #781)", "CRS undefined was read as EPSG:4326"),
        ["decimal-integer.parquet"] = ("NET-054 (tracked by #781)", "Actual:   12345"),
    };

    public static TheoryData<string> VectorFiles() => [.. CorpusFile.NamesWithExtension(".gml", ".fgb", ".parquet")];

    [Theory]
    [MemberData(nameof(VectorFiles))]
    public Task ReadAsync_FileWrittenByAnotherTool_ReturnsTheRecordedFeatures(string name)
        => KnownGaps.TryGetValue(name, out var gap)
            ? ExpectedFailure.WaitingOnAsync(gap.Issue, gap.Symptom, () => AssertReadsRecordedFeaturesAsync(CorpusFile.Get(name)))
            : AssertReadsRecordedFeaturesAsync(CorpusFile.Get(name));

    private static async Task AssertReadsRecordedFeaturesAsync(CorpusFile file)
    {
        VectorPayloadFeatureSet actual;
        try
        {
            await using var stream = File.OpenRead(file.FullPath);
            actual = await VectorPayloadReaders.ReadAsync(stream, FormatOf(file.Name));
        }
        catch (NotSupportedException) when (FilesThatMayBeRefused.Contains(file.Name) || file.Crs == "custom")
        {
            return;
        }

        var expected = file.Expected.GetProperty("features").EnumerateArray().ToList();
        Assert.Equal(expected.Count, actual.Features.Count);
        foreach (var (feature, recorded) in actual.Features.Zip(expected))
        {
            AssertGeometry(recorded.GetProperty("wkt").GetString()!, feature.Geometry);
            AssertAttributes(recorded.GetProperty("attributes"), feature.Attributes);
            AssertCrs(file.Crs, feature.Geometry!.SRID);
        }
    }

    private static void AssertGeometry(string recordedWkt, NetTopologySuite.Geometries.Geometry? actual)
    {
        Assert.True(actual is not null, $"The reader returned no geometry for {recordedWkt}.");
        if (recordedWkt.Contains("CIRCULARSTRING", StringComparison.Ordinal))
        {
            AssertFollowsArc(actual);
            return;
        }

        var expected = new WKTReader().Read(recordedWkt);
        Assert.Equal(expected.GeometryType, actual.GeometryType);
        Assert.Equal(expected.Coordinates.Length, actual.Coordinates.Length);
        foreach (var (recorded, read) in expected.Coordinates.Zip(actual.Coordinates))
        {
            Assert.Equal(recorded.X, read.X, 9);
            Assert.Equal(recorded.Y, read.Y, 9);
            Assert.True(recorded.Z.Equals(read.Z), $"Height {recorded.Z} was read as {read.Z}.");
        }
    }

    private static void AssertFollowsArc(NetTopologySuite.Geometries.Geometry actual)
    {
        var topOfArc = new Point(600100, 2400100);
        var onDiagonal = new Point(600100 - (100 / Math.Sqrt(2)), 2400000 + (100 / Math.Sqrt(2)));
        Assert.Equal(0, actual.Distance(topOfArc), 0);
        Assert.Equal(0, actual.Distance(onDiagonal), 0);
    }

    private static void AssertAttributes(JsonElement recorded, IReadOnlyDictionary<string, JsonElement> actual)
    {
        foreach (var attribute in recorded.EnumerateObject().Where(item => !SourceIdentifierColumns.Contains(item.Name)))
        {
            var value = actual.TryGetValue(attribute.Name, out var found) ? found : default;
            switch (attribute.Value.ValueKind)
            {
                case JsonValueKind.Null:
                    Assert.True(
                        value.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined,
                        $"Null '{attribute.Name}' was read as {value.ValueKind} '{value}'.");
                    break;
                case JsonValueKind.Number:
                    Assert.Equal(JsonValueKind.Number, value.ValueKind);
                    Assert.Equal(attribute.Value.GetDecimal(), value.GetDecimal());
                    break;
                default:
                    Assert.Equal(attribute.Value.GetString(), value.GetString());
                    break;
            }
        }
    }

    private static void AssertCrs(string? recorded, int srid)
    {
        var expected = recorded is null or "custom" ? 0 : int.Parse(recorded[(recorded.IndexOf(':') + 1)..]);
        Assert.True(srid <= 0 == (expected == 0) && (expected == 0 || srid == expected), $"CRS {recorded ?? "undefined"} was read as EPSG:{srid}.");
    }

    private static VectorPayloadFormat FormatOf(string name) => Path.GetExtension(name) switch
    {
        ".gml" => VectorPayloadFormat.Gml,
        ".fgb" => VectorPayloadFormat.FlatGeobuf,
        ".parquet" => VectorPayloadFormat.GeoParquet,
        var extension => throw new ArgumentOutOfRangeException(nameof(name), extension, "Unknown corpus file type."),
    };
}
