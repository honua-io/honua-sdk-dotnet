using Honua.Sdk.Admin.Models;
using Honua.Sdk.Geometry.Vector;
using Honua.Sdk.SharedScenarios.Tests.Suite;

namespace Honua.Sdk.SharedScenarios.Tests.Live;

/// <summary>Reads the files that the server exports with the SDK's own readers.</summary>
[Collection(LiveServerCollection.Name)]
[Trait("Category", "Live")]
public sealed class LiveExportTests(LiveServer server)
{
    [LiveFact]
    public async Task GeoParquetExport_IsReadWithTheValuesThatWereImported()
    {
        using var timeout = LiveServer.CreateTimeout();
        await using var layer = await DisposableLayer.CreateAsync(server, timeout.Token);
        await using var export = await server.Clients.Admin.ExportLayerAsync(
            new LayerExportRequest
            {
                ServiceName = layer.Names.Service,
                LayerId = layer.Names.LayerId,
                Format = LayerExportFormats.GeoParquet,
            },
            timeout.Token);
        using var file = new MemoryStream();
        await export.Content!.CopyToAsync(file, timeout.Token);
        file.Position = 0;

        var read = await VectorPayloadReaders.ReadAsync(file, VectorPayloadFormat.GeoParquet, cancellationToken: timeout.Token);

        Assert.Equal(
            ["one|open|12.25|3|-157.9 21.3", "three|open|7.75|5|-157.7 21.5", "two|open|0.5|4|-157.8 21.4"],
            read.Features.Select(Describe).Order(StringComparer.Ordinal));
    }

    private static string Describe(VectorPayloadFeature feature)
    {
        var position = feature.Geometry!.Coordinate;
        var values = new[] { "name", "status", "amount", "priority" }.Select(name => feature.Attributes[name]);
        return string.Create(CultureInfo.InvariantCulture, $"{string.Join('|', values)}|{position.X} {position.Y}");
    }
}
