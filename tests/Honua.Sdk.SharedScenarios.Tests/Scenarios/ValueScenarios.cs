using System.Numerics;
using Honua.Sdk.Geometry;
using Honua.Sdk.Geometry.Vector;
using Honua.Sdk.GeoServices.FeatureServer;
using Honua.Sdk.GeoServices.FeatureServer.Models;
using Honua.Sdk.SharedScenarios.Tests.Reading;
using Honua.Sdk.SharedScenarios.Tests.Suite;
using NetTopologySuite.Geometries;

namespace Honua.Sdk.SharedScenarios.Tests.Scenarios;

/// <summary>Values and shapes: large numbers, nulls, multipart polygons, coordinate systems and file sources.</summary>
internal static class ValueScenarios
{
    private const string CombinedOrder = "amount ASC, objectid DESC";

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
            var condition = IsFile(run)
                ? $"big_value = {maximum}"
                : run.Reader.Equal("big_value", long.Parse(maximum, CultureInfo.InvariantCulture));
            var matches = await ReadEdgeAsync(run, condition, cancellationToken).ConfigureAwait(false);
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
            var zones = ZonesOf(run);
            var query = new SourceQuery { Ids = SampleIds(run, zones.Name), OutputCrs = "EPSG:999999" };
            var error = await Record
                .ExceptionAsync(() => run.Reader.CollectAsync(zones.Layer, query, cancellationToken))
                .ConfigureAwait(false);
            run.Observations["unknownCrsTypedError"] = error is HonuaException;
        }).ConfigureAwait(false);
    }

    public static Task HonourCombinedQueryAsync(ScenarioRun run, CancellationToken cancellationToken)
        => run.StepAsync("read", async () =>
        {
            var ids = Rows.Of(IsFile(run)
                ? new FeatureQueryResult { Features = await ReadCombinedFileAsync(run, cancellationToken).ConfigureAwait(false) }
                : await ReadCombinedLayerAsync(run, cancellationToken).ConfigureAwait(false)).Ids;
            run.Observations["rowCount"] = ids.Count;
            run.Observations["orderedIdsSha256"] = IdHash.OfText(ids.Select(id => id.ToString(CultureInfo.InvariantCulture)));
        });

    private static Task<FeatureQueryResult> ReadCombinedLayerAsync(ScenarioRun run, CancellationToken cancellationToken)
    {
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
            OrderBy = CombinedOrder
        };
        return run.Reader.CollectAsync(ConformanceLayers.Points50K, query, cancellationToken);
    }

    private static Task<IReadOnlyList<FeatureRecord>> ReadCombinedFileAsync(ScenarioRun run, CancellationToken cancellationToken)
    {
        JsonElement Expected(string name) => run.Environment.Expected($"queries.combinedInFile.{name}");
        var box = QueryScenarios.Box(Expected("bbox"));
        var query = new VectorPayloadQuery
        {
            Where = Expected("where").GetString(),
            Bounds = new Envelope(box.MinX, box.MaxX, box.MinY, box.MaxY),
            TimeField = "observed_at",
            TimeFrom = Expected("timeFrom").GetDateTimeOffset(),
            TimeTo = Expected("timeTo").GetDateTimeOffset(),
            OrderBy = CombinedOrder
        };
        return ReadFileAsync(run, ConformanceLayers.Points900, query, cancellationToken);
    }

    private static async Task<IReadOnlyList<FeatureRecord>> ReadEdgeAsync(
        ScenarioRun run, string? where, CancellationToken cancellationToken)
    {
        if (!IsFile(run))
        {
            var query = new SourceQuery { Where = where };
            return (await run.Reader.CollectAsync(ConformanceLayers.Edge, query, cancellationToken).ConfigureAwait(false)).Features;
        }

        return await ReadFileAsync(run, ConformanceLayers.Edge, new VectorPayloadQuery { Where = where }, cancellationToken)
            .ConfigureAwait(false);
    }

    private static async Task<IReadOnlyList<FeatureRecord>> ReadFileAsync(
        ScenarioRun run, int layer, VectorPayloadQuery query, CancellationToken cancellationToken)
    {
        var (format, exportFormat) = run.Case.Transport == "flatgeobuf"
            ? (VectorPayloadFormat.FlatGeobuf, FeatureServerFormat.FlatGeobuf)
            : (VectorPayloadFormat.GeoParquet, FeatureServerFormat.Parquet);
        var file = await run.Clients.FeatureServer
            .QueryStreamAsync(
                ConformanceLayers.Service, layer, new FeatureServerQueryParams { OutFields = "*", Format = exportFormat }, cancellationToken)
            .ConfigureAwait(false);
        await using var _ = file.ConfigureAwait(false);
        VectorPayloadFeatureSet? export = null;
        var error = await Record.ExceptionAsync(async () => export = await VectorPayloadReaders
            .ReadAsync(file, format, new VectorPayloadReadOptions { Query = query }, cancellationToken)
            .ConfigureAwait(false)).ConfigureAwait(false);
        run.Observations["readerLoaded"] = !ReaderLoad.Failed(error);
        if (export is null)
        {
            throw error!;
        }

        return export.Features.Select(feature => new FeatureRecord
        {
            Id = feature.Id ?? Json.NumberText(feature.Attributes["objectid"]),
            Attributes = feature.Attributes,
            Geometry = feature.GeometryJson
        }).ToArray();
    }

    private static async Task ReadSamplesAsync(ScenarioRun run, string coordinateSystem, CancellationToken cancellationToken)
    {
        var zones = ZonesOf(run);
        var ids = SampleIds(run, zones.Name);
        var result = await run.Reader
            .CollectAsync(zones.Layer, new SourceQuery { Ids = ids, OutputCrs = coordinateSystem }, cancellationToken)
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
        => HonuaSpatialReference.TryParse(result.Crs, out var stated) ? stated.LatestWkid : null;

    private static (int Layer, string Name) ZonesOf(ScenarioRun run)
        => run.Case.Text("srid") == "3851"
            ? (ConformanceLayers.ZonesNorthFirst, "zones_north_first")
            : (ConformanceLayers.Zones, "zones_utm");

    private static long[] SampleIds(ScenarioRun run, string layerName)
        => run.Environment.Expected($"layers.{layerName}.samples").EnumerateArray()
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
