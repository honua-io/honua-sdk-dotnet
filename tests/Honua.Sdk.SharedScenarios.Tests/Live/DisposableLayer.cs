using System.Text;
using Honua.Sdk.Admin.Models;
using Honua.Sdk.SharedScenarios.Tests.Reading;

namespace Honua.Sdk.SharedScenarios.Tests.Live;

/// <summary>A new editable layer with three points, which is deleted at the end.</summary>
internal sealed class DisposableLayer : IAsyncDisposable
{
    private const string Rows = """
        {"type":"FeatureCollection","features":[
          {"type":"Feature","geometry":{"type":"Point","coordinates":[-157.9,21.3]},"properties":{"name":"one","status":"open","amount":12.25,"priority":3}},
          {"type":"Feature","geometry":{"type":"Point","coordinates":[-157.8,21.4]},"properties":{"name":"two","status":"open","amount":0.5,"priority":4}},
          {"type":"Feature","geometry":{"type":"Point","coordinates":[-157.7,21.5]},"properties":{"name":"three","status":"open","amount":7.75,"priority":5}}]}
        """;

    /// <summary>The column that holds a JSON document.</summary>
    public const string Document = "properties";

    private readonly HttpClient _http;
    private readonly string _connectionId;

    private DisposableLayer(HttpClient http, string connectionId, PublishedLayer names)
    {
        _http = http;
        _connectionId = connectionId;
        Names = names;
    }

    public PublishedLayer Names { get; }

    public static async Task<DisposableLayer> CreateAsync(LiveServer server, CancellationToken cancellationToken)
    {
        var admin = server.Clients.Admin;
        var name = $"sdk_live_{Guid.NewGuid():N}";
        using var content = new MemoryStream(Encoding.UTF8.GetBytes(Rows));
        var import = await admin.ImportDatasetAsync(
            new DatasetImportRequest { TableName = name, Content = content, FileName = $"{name}.geojson" },
            cancellationToken).ConfigureAwait(false);
        var table = import.Result ?? throw new InvalidOperationException("The server did not import the layer at once.");
        var connection = (await admin.ListConnectionsAsync(cancellationToken).ConfigureAwait(false))
            .Single(candidate => candidate.StorageType == "managed").ConnectionId.ToString();
        var layer = await admin.PublishLayerAsync(connection, new PublishLayerRequest
        {
            Schema = table.Schema!,
            Table = table.PhysicalTableName!,
            LayerName = name,
            ServiceName = name,
            PrimaryKey = "id",
            Fields = ["name", "status", "amount", "priority", Document],
            StorageMode = "managed",
            Capabilities = ["Query", "Create", "Update", "Delete", "Editing"]
        }, cancellationToken).ConfigureAwait(false);
        var http = new HttpClient { BaseAddress = server.Environment.Server };
        http.DefaultRequestHeaders.Add("X-API-Key", server.Environment.ApiKey);
        var layerId = layer.ServiceLayerIndex
            ?? throw new InvalidOperationException($"Published layer '{name}' (storage id {layer.LayerId}) has no service layer index.");
        return new DisposableLayer(http, connection, new PublishedLayer(name, name, layer.LayerId)
        {
            LayerId = layerId
        });
    }

    // The SDK has no call that deletes a layer.
    public async ValueTask DisposeAsync()
    {
        using (_http)
        {
            var path = $"/api/v1/admin/connections/{_connectionId}/layers/{Names.CollectionId}";
            using var response = await _http.DeleteAsync(new Uri(path, UriKind.Relative)).ConfigureAwait(false);
            response.EnsureSuccessStatusCode();
        }
    }
}
