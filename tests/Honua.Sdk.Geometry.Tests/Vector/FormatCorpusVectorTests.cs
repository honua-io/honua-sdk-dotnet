// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Text.Json;
using System.Text.RegularExpressions;
using Honua.Sdk.Geometry.Vector;
using Honua.Sdk.Testing;
using NetTopologySuite.Geometries;
using NetTopologySuite.IO;

namespace Honua.Sdk.Geometry.Tests.Vector;

public sealed class FormatCorpusVectorTests
{
    private static readonly string[] SourceIdentifierColumns = ["fid", "gml_id"];

    private static readonly string[] FilesThatMayBeRefused = ["snappy.parquet", "zstd.parquet"];

    public static TheoryData<string> VectorFiles() => [.. CorpusFile.NamesWithExtension(".gml", ".fgb", ".parquet")];

    [Theory]
    [MemberData(nameof(VectorFiles))]
    public Task ReadAsync_FileWrittenByAnotherTool_ReturnsTheRecordedFeatures(string name)
        => AssertReadsRecordedFeaturesAsync(CorpusFile.Get(name));

    [Theory]
    [InlineData("undefined-crs.parquet", null)]
    [InlineData("custom-crs.parquet", "Corpus Albers")]
    [InlineData("unidentified-crs.parquet", "NAD83 / UTM zone 4N")]
    [InlineData("second-authority-crs.parquet", "ESRI:102008")]
    public async Task GeoParquet_FeatureSetNamesTheCrsOfTheFile(string name, string? expected)
    {
        await using var stream = File.OpenRead(CorpusFile.Get(name).FullPath);

        var actual = await VectorPayloadReaders.ReadAsync(stream, VectorPayloadFormat.GeoParquet);

        Assert.Equal(expected, actual.Crs);
    }

    private static async Task AssertReadsRecordedFeaturesAsync(CorpusFile file)
    {
        VectorPayloadFeatureSet actual;
        try
        {
            await using var stream = File.OpenRead(file.FullPath);
            actual = await VectorPayloadReaders.ReadAsync(stream, FormatOf(file.Name));
        }
        catch (NotSupportedException) when (FilesThatMayBeRefused.Contains(file.Name))
        {
            return;
        }

        var expected = file.Expected.GetProperty("features").EnumerateArray().ToList();
        Assert.True(expected.Count == actual.Features.Count, $"{expected.Count} features were read as {actual.Features.Count}.");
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
            AssertHoldsEveryMember(recordedWkt, actual);
            AssertFollowsArc(recordedWkt, actual);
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

    // The WKT reader has no curve types, so the positions that define a curve are read as a straight one.
    private static void AssertHoldsEveryMember(string recordedWkt, NetTopologySuite.Geometries.Geometry actual)
    {
        var isCompound = recordedWkt.StartsWith("COMPOUNDCURVE", StringComparison.Ordinal);
        var straightWkt = recordedWkt
            .Replace("COMPOUNDCURVE", "MULTILINESTRING", StringComparison.Ordinal)
            .Replace("MULTICURVE", "MULTILINESTRING", StringComparison.Ordinal)
            .Replace("MULTISURFACE", "MULTIPOLYGON", StringComparison.Ordinal)
            .Replace("CURVEPOLYGON", "POLYGON", StringComparison.Ordinal)
            .Replace("CIRCULARSTRING", "LINESTRING", StringComparison.Ordinal);
        if (!straightWkt.StartsWith("GEOMETRYCOLLECTION", StringComparison.Ordinal))
        {
            straightWkt = Regex.Replace(straightWkt, "(?<=[(,]) *(LINESTRING|POLYGON) *", string.Empty);
        }

        var expected = new WKTReader().Read(straightWkt);
        Assert.Equal(isCompound ? "LineString" : expected.GeometryType, actual.GeometryType);
        Assert.Equal(isCompound ? 1 : expected.NumGeometries, actual.NumGeometries);
        for (var member = 0; member < actual.NumGeometries; member++)
        {
            var recorded = isCompound ? expected : expected.GetGeometryN(member);
            var read = actual.GetGeometryN(member);
            Assert.Equal(recorded.Dimension, read.Dimension);
            Assert.Equal(recorded.Coordinates[0], read.Coordinates[0]);
            Assert.Equal(recorded.Coordinates[^1], read.Coordinates[^1]);
            Assert.All(recorded.Coordinates, position => Assert.True(
                read.Coordinates.Any(vertex => vertex.Distance(position) < 1e-6), $"{position} is missing from member {member}."));
        }
    }

    private static void AssertFollowsArc(string recordedWkt, NetTopologySuite.Geometries.Geometry actual)
    {
        var isSurface = recordedWkt.Contains("CURVEPOLYGON", StringComparison.Ordinal);
        Assert.Equal(isSurface ? Dimension.Surface : Dimension.Curve, actual.Dimension);

        const double toleranceInMetres = 0.5;
        var curve = isSurface ? actual.Boundary : actual;
        double[] degrees = isSurface ? [90, 135, 225, 315] : [90, 135, 45];
        foreach (var angle in degrees.Select(double.DegreesToRadians))
        {
            var onArc = new Point(600100 + (100 * Math.Cos(angle)), 2400000 + (100 * Math.Sin(angle)));
            var distance = curve.Distance(onArc);
            Assert.True(distance <= toleranceInMetres, $"The curve runs {distance:F1} m away from the arc.");
        }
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
                case JsonValueKind.Object:
                    Assert.Equal(JsonValueKind.Number, value.ValueKind);
                    Assert.Equal(attribute.Value.GetProperty("decimal").GetString(), value.GetRawText());
                    break;
                case JsonValueKind.True or JsonValueKind.False:
                    Assert.Equal(attribute.Value.ValueKind, value.ValueKind);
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
        Assert.True(Math.Max(srid, 0) == expected, $"CRS {recorded ?? "undefined"} was read as EPSG:{srid}.");
    }

    private static VectorPayloadFormat FormatOf(string name) => Path.GetExtension(name) switch
    {
        ".gml" => VectorPayloadFormat.Gml,
        ".fgb" => VectorPayloadFormat.FlatGeobuf,
        ".parquet" => VectorPayloadFormat.GeoParquet,
        var extension => throw new ArgumentOutOfRangeException(nameof(name), extension, "Unknown corpus file type."),
    };
}
