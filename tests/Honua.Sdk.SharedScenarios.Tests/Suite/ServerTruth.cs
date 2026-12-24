namespace Honua.Sdk.SharedScenarios.Tests.Suite;

/// <summary>Reads the state of the server over plain HTTP, without the SDK or the proxy.</summary>
internal sealed class ServerTruth : IDisposable
{
    private readonly HttpClient _http;

    public ServerTruth(Uri server, string apiKey)
    {
        _http = new HttpClient { BaseAddress = server };
        _http.DefaultRequestHeaders.Add("X-API-Key", apiKey);
    }

    public async Task<int> CountAsync(int layer, string where, CancellationToken cancellationToken)
    {
        var response = await QueryAsync(layer, $"where={Uri.EscapeDataString(where)}&returnCountOnly=true", cancellationToken)
            .ConfigureAwait(false);
        return response.GetProperty("count").GetInt32();
    }

    public async Task<IReadOnlyList<JsonElement>> AttributesAsync(int layer, string where, CancellationToken cancellationToken)
    {
        var response = await QueryAsync(layer, $"where={Uri.EscapeDataString(where)}&outFields=*", cancellationToken)
            .ConfigureAwait(false);
        return response.GetProperty("features").EnumerateArray()
            .Select(feature => feature.GetProperty("attributes"))
            .ToArray();
    }

    public async Task<string?> StatusAsync(int layer, long objectId, CancellationToken cancellationToken)
    {
        var rows = await AttributesAsync(layer, $"objectid = {objectId}", cancellationToken).ConfigureAwait(false);
        return rows.Count == 1 ? rows[0].GetProperty("status").GetString() : null;
    }

    public void Dispose() => _http.Dispose();

    private async Task<JsonElement> QueryAsync(int layer, string query, CancellationToken cancellationToken)
    {
        var path = $"/rest/services/{ConformanceLayers.Service}/FeatureServer/{layer}/query?f=json&{query}";
        var body = await _http.GetStringAsync(new Uri(path, UriKind.Relative), cancellationToken).ConfigureAwait(false);
        using var document = JsonDocument.Parse(body);
        return document.RootElement.Clone();
    }
}

internal static class ConformanceLayers
{
    public const string Service = "sdk_conformance";
    public const int Points50K = 72001;
    public const int Points100K = 72002;
    public const int Edge = 72003;
    public const int Zones = 72004;
    public const int PointsFiltered = 72005;
    public const int Editable = 72006;
    public const int Replica = 72007;
    public const int Points900 = 72008;
    public const int ZonesNorthFirst = 72009;

    /// <summary>An id that no layer has.</summary>
    public const int Missing = 79999;
}
