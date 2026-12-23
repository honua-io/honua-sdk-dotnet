using System.Numerics;
using Honua.Sdk.Geometry.Vector;
using Honua.Sdk.GeoServices.FeatureServer.Models;
using Honua.Sdk.SharedScenarios.Tests.Reading;
using Honua.Sdk.SharedScenarios.Tests.Suite;
using NetTopologySuite.Geometries;

namespace Honua.Sdk.SharedScenarios.Tests.Scenarios;

/// <summary>Values and shapes: large numbers, nulls, multipart polygons, coordinate systems and file sources.</summary>
internal static class ValueScenarios
{
    public static async Task KeepLargeNumbersAsync(ScenarioRun run, CancellationToken cancellationToken)
    {
        var maximum = run.Environment.Expected("layers.edge.maxInt64").GetString()!;
        IReadOnlyList<FeatureRecord> rows = [];
        await run.StepAsync("read", async () =>
        {
            rows = await ReadEdgeAsync(run, where: null, cancellationToken).ConfigureAwait(false);
            run.Observations["idsSha256"] = IdHash.OfNumbers(rows.Select(Rows.IdOf));
            run.Observations["bigValuesSha256"] = IdHash.OfNumbers(rows.Select(BigValue));
            run.Observations["amountsSha256"] = IdHash.OfText(rows.OrderBy(Rows.IdOf).Select(ShortestAmount));
        }).ConfigureAwait(false);
        await run.StepAsync("select", async () =>
        {
            // The SDK's file reader takes no filter, so the caller selects from the rows it returned.
            var matches = IsFile(run)
                ? rows.Where(row => BigValue(row) == BigInteger.Parse(maximum, CultureInfo.InvariantCulture)).ToArray()
                : await ReadEdgeAsync(
                    run, run.Reader.Equal("big_value", long.Parse(maximum, CultureInfo.InvariantCulture)), cancellationToken).ConfigureAwait(false);
            run.Observations["matchCount"] = matches.Count;
            run.Observations["matchedId"] = Rows.IdOf(matches[0]).ToString(CultureInfo.InvariantCulture);
            run.Observations["matchedValue"] = BigValue(matches[0]).ToString(CultureInfo.InvariantCulture);
        }).ConfigureAwait(false);
    }

    public static Task KeepNullsAndPartsAsync(ScenarioRun run, CancellationToken cancellationToken)
        => run.StepAsync("read", async () =>
        {
            // EPSG:4326 is what a transport without an output coordinate system returns.
            var query = new SourceQuery { OutputCrs = run.Case.Transport == "odata" ? null : "EPSG:4326" };
            var rows = (await run.Reader.CollectAsync(ConformanceLayers.Edge, query, cancellationToken).ConfigureAwait(false)).Features;
            run.Observations["rowCount"] = rows.Count;
            run.Observations["nullGeometryCount"] = rows.Count(row => !HasGeometry(row));
            run.Observations["nullNoteCount"] = rows.Count(row => NoteOf(row).ValueKind == JsonValueKind.Null);
            run.Observations["emptyNoteCount"] = rows.Count(row => NoteOf(row) is { ValueKind: JsonValueKind.String } note && note.GetString()!.Length == 0);
            var polygons = rows.Where(HasGeometry)
                .Select(row => run.Reader.ReadGeometry(row.Geometry!.Value))
                .SelectMany(shape => Enumerable.Range(0, shape.NumGeometries).Select(shape.GetGeometryN))
                .Cast<Polygon>()
                .ToArray();
            run.Observations["partCount"] = polygons.Length;
            run.Observations["holeCount"] = polygons.Sum(polygon => polygon.NumInteriorRings);
            run.Observations["areaSquareDegrees"] = polygons.Sum(polygon => polygon.Area);
        });

    public static async Task NameCoordinateSystemsAsync(ScenarioRun run, CancellationToken cancellationToken)
    {
        var spelling = run.Case.Text("spelling");
        await run.StepAsync("read", () => ReadSamplesAsync(run, spelling.Replace("{srid}", run.Case.Text("srid"), StringComparison.Ordinal), cancellationToken))
            .ConfigureAwait(false);
        await run.StepAsync("unknown code", async () =>
        {
            var query = new SourceQuery { Ids = SampleIds(run), OutputCrs = "EPSG:999999" };
            var error = await Record
                .ExceptionAsync(() => run.Reader.CollectAsync(ConformanceLayers.Zones, query, cancellationToken))
                .ConfigureAwait(false);
            run.Observations["unknownCrsTypedError"] = error is HonuaException;
        }).ConfigureAwait(false);
    }

    public static Task HonourCombinedQueryAsync(ScenarioRun run, CancellationToken cancellationToken)
        => run.StepAsync("read", async () =>
        {
            if (IsFile(run))
            {
                var rows = await ReadFileAsync(run, ConformanceLayers.Points900, cancellationToken).ConfigureAwait(false);
                throw new MissingSdkCapabilityException(
                    $"The SDK read all {rows.Count} rows of the file, but its file readers take no filter, bounds, time range or order.");
            }

            JsonElement Expected(string name) => run.Environment.Expected($"queries.combined.{name}");
            var query = new SourceQuery
            {
                Where = Expected("where").GetString(),
                Bbox = QueryScenarios.Box(Expected("bbox")),
                TimeFilter = new FeatureTimeFilter
                {
                    Start = Expected("timeFrom").GetDateTimeOffset(),
                    End = Expected("timeTo").GetDateTimeOffset()
                },
                OrderBy = "amount ASC, objectid DESC"
            };
            var ids = Rows.Of(await run.Reader
                .CollectAsync(ConformanceLayers.Points50K, query, cancellationToken)
                .ConfigureAwait(false)).Ids;
            run.Observations["rowCount"] = ids.Count;
            run.Observations["orderedIdsSha256"] = IdHash.OfText(ids.Select(id => id.ToString(CultureInfo.InvariantCulture)));
        });

    private static async Task<IReadOnlyList<FeatureRecord>> ReadEdgeAsync(
        ScenarioRun run, string? where, CancellationToken cancellationToken)
    {
        if (!IsFile(run))
        {
            var query = new SourceQuery { Where = where };
            return (await run.Reader.CollectAsync(ConformanceLayers.Edge, query, cancellationToken).ConfigureAwait(false)).Features;
        }

        return await ReadFileAsync(run, ConformanceLayers.Edge, cancellationToken).ConfigureAwait(false);
    }

    private static async Task<IReadOnlyList<FeatureRecord>> ReadFileAsync(ScenarioRun run, int layer, CancellationToken cancellationToken)
    {
        var format = run.Case.Transport == "flatgeobuf" ? VectorPayloadFormat.FlatGeobuf : VectorPayloadFormat.GeoParquet;
        var export = await run.Clients.FeatureServer
            .QueryVectorAsync(
                ConformanceLayers.Service, layer, new FeatureServerQueryParams { OutFields = "*" }, format, cancellationToken)
            .ConfigureAwait(false);
        return export.Features.Select(feature => new FeatureRecord
        {
            Id = feature.Id ?? Json.NumberText(feature.Attributes["objectid"]),
            Attributes = feature.Attributes,
            Geometry = feature.GeometryJson
        }).ToArray();
    }

    private static async Task ReadSamplesAsync(ScenarioRun run, string coordinateSystem, CancellationToken cancellationToken)
    {
        var ids = SampleIds(run);
        var result = await run.Reader
            .CollectAsync(ConformanceLayers.Zones, new SourceQuery { Ids = ids, OutputCrs = coordinateSystem }, cancellationToken)
            .ConfigureAwait(false);
        for (var sample = 0; sample < ids.Length; sample++)
        {
            var row = result.Features.Single(feature => Rows.IdOf(feature) == ids[sample]);
            run.Observations[$"sample{sample}Vertices"] = run.Reader.ReadGeometry(row.Geometry!.Value).Coordinates
                .SkipLast(1)
                .Select(vertex => new[] { vertex.X, vertex.Y })
                .ToArray();
        }

        run.Observations["resultSrid"] = StatedSrid(result)
            ?? throw new MissingSdkCapabilityException("The SDK's result does not say which coordinate system its coordinates use.");
    }

    private static int? StatedSrid(FeatureQueryResult result)
    {
        if (result.Extent?.Crs is { } name)
        {
            return int.Parse(name.Split(':', '/')[^1], CultureInfo.InvariantCulture);
        }

        return result.Features[0].Geometry is { } geometry
            && geometry.TryGetProperty("spatialReference", out var reference)
            && reference.TryGetProperty("latestWkid", out var code) | reference.TryGetProperty("wkid", out var wkid)
                ? (code.ValueKind == JsonValueKind.Number ? code : wkid).GetInt32()
                : null;
    }

    private static long[] SampleIds(ScenarioRun run)
        => run.Environment.Expected("layers.zones_utm.samples").EnumerateArray()
            .Select(sample => sample.GetProperty("id").GetInt64()).ToArray();

    private static bool IsFile(ScenarioRun run) => run.Case.Text("source") != "live";

    private static BigInteger BigValue(FeatureRecord row)
        => BigInteger.Parse(Json.NumberText(row.Attributes["big_value"]), CultureInfo.InvariantCulture);

    /// <summary>Division by a one with many decimals removes the trailing zeros of a decimal.</summary>
    private static string ShortestAmount(FeatureRecord row)
        => (decimal.Parse(Json.NumberText(row.Attributes["amount"]), NumberStyles.Float, CultureInfo.InvariantCulture)
            / 1.0000000000000000000000000000m).ToString(CultureInfo.InvariantCulture);

    /// <summary>A row without the column is an error, so a dropped null is not counted as a null.</summary>
    private static JsonElement NoteOf(FeatureRecord row) => row.Attributes["note"];

    private static bool HasGeometry(FeatureRecord row) => row.Geometry is { ValueKind: JsonValueKind.Object };
}
