// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Web;
using Honua.Sdk.Admin;
using Honua.Sdk.AI.Mcp;
using Honua.Sdk.Catalogs.Records;
using Honua.Sdk.Catalogs.Stac;
using Honua.Sdk.Catalogs.Stac.Models;
using Honua.Sdk.GeoServices.FeatureServer;
using Honua.Sdk.GeoServices.FeatureServer.Models;
using Honua.Sdk.GeoServices.Portal;
using Honua.Sdk.OgcFeatures;
using Honua.Sdk.OgcFeatures.OData;
using Honua.Sdk.OgcFeatures.Wfs;
using Honua.Sdk.OgcFeatures.Wfs.Models;

namespace Honua.Sdk.MetaSmoke.Tests.Failures;

/// <summary>One page a server returns, and the number of the page it names as the next one.</summary>
internal sealed record ScriptedPage(int[] Rows, int? Next, int TotalRows);

/// <summary>A client that reads pages, and how its protocol names and writes a page.</summary>
internal sealed record PagedClient(
    Func<RestClientHost, Task<IReadOnlyList<int>>> ReadRowsAsync,
    Func<PageRequest, int> PageNumber,
    Func<PageRequest, ScriptedPage, object> Write,
    bool ReadsUntilAPageIsEmpty = false)
{
    public async Task<HttpResponseMessage> AnswerAsync(HttpRequestMessage message, Func<int, ScriptedPage> server, CancellationToken cancellationToken)
    {
        var body = message.Content is null ? "{}" : await message.Content.ReadAsStringAsync(cancellationToken);
        var request = new PageRequest(message.RequestUri!, JsonElement.Parse(body));
        var number = PageNumber(request);
        var isPastTheEnd = ReadsUntilAPageIsEmpty && number > 1 && server(number - 1).Next is null;
        var page = Write(request, isPastTheEnd ? new ScriptedPage([], null, TotalRows: 0) : server(number));
        return new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(JsonSerializer.Serialize(page), Encoding.UTF8, "application/json"),
            RequestMessage = message,
        };
    }
}

internal sealed record PageRequest(Uri Address, JsonElement Body)
{
    public int Number(string parameter, int absent)
        => int.TryParse(HttpUtility.ParseQueryString(Address.Query)[parameter], CultureInfo.InvariantCulture, out var number) ? number : absent;
}

internal static class PagedClients
{
    private const string ConnectionId = "11111111-1111-1111-1111-111111111111";

    public static readonly IReadOnlyDictionary<string, PagedClient> All = new Dictionary<string, PagedClient>
    {
        ["OgcFeatures"] = Linked(host => RowsAsync(
            host.Client<HonuaOgcFeaturesClient>().GetItemsPagesAsync("parcels"), page => page.Features!.Select(feature => $"{feature.Id}"))),
        ["Records"] = Linked(host => RowsAsync(
            host.Client<HonuaOgcRecordsClient>().GetRecordsPagesAsync("parcels"), page => page.Records!.Select(record => $"{record.Id}"))),
        ["StacItems"] = Linked(host => RowsAsync(
            host.Client<HonuaStacClient>().GetItemsPagesAsync("parcels"), page => page.Features!.Select(item => item.Id))),
        ["StacSearch"] = Linked(host => RowsAsync(
            host.Client<HonuaStacClient>().SearchPagesAsync(), page => page.Features!.Select(item => item.Id))),
        ["StacPostSearch"] = new(
            host => RowsAsync(
                host.Client<HonuaStacClient>().PostSearchPagesAsync(new StacSearchRequest()), page => page.Features!.Select(item => item.Id)),
            request => request.Body.TryGetProperty("page", out var page) ? page.GetInt32() : 1,
            (request, page) => Features(page, page.Next is null
                ? []
                : [new { rel = "next", href = request.Address.AbsoluteUri, method = "POST", body = new { page = page.Next } }])),
        ["OData"] = new(
            host => RowsAsync(
                host.Client<HonuaODataClient>().QueryPagesAsync("Features"), page => page.Entities.Select(entity => $"{entity.GetProperty("ObjectId")}")),
            PageParameter,
            (request, page) => new Dictionary<string, object?>
            {
                ["value"] = page.Rows.Select(row => new { ObjectId = row }),
                ["@odata.nextLink"] = NextAddress(request, page),
            }),
        ["FeatureServer"] = new(
            host => RowsAsync(
                host.Client<HonuaFeatureServerClient>().QueryPagesAsync("parcels", 0, new FeatureServerQueryParams()),
                page => page.Features!.Select(feature => $"{feature.Attributes!["OBJECTID"]}")),
            request => request.Number("resultOffset", 0) + 1,
            (_, page) => new
            {
                objectIdFieldName = "OBJECTID",
                features = page.Rows.Select(row => new { attributes = new { OBJECTID = row } }),
                exceededTransferLimit = page.Next is not null,
            },
            ReadsUntilAPageIsEmpty: true),
        ["Wfs"] = new(
            host => RowsAsync(
                host.Client<HonuaWfsClient>().GetFeaturePagesAsync(new GetFeaturesRequest { TypeNames = "parcels" }),
                page => page.Features.Select(feature => $"{feature.Id}")),
            request => request.Number("STARTINDEX", 0) + 1,
            (_, page) => new { type = "FeatureCollection", numberMatched = page.TotalRows, numberReturned = page.Rows.Length, features = GeoJson(page) }),
        ["Portal"] = new(
            host => RowsAsync(host.Client<HonuaPortalClient>().SearchPagesAsync(), page => page.Results.Select(item => item.Id!)),
            request => request.Number("start", 1),
            (_, page) => new
            {
                query = "",
                total = page.TotalRows,
                start = 1,
                num = 1,
                nextStart = page.Next ?? -1,
                results = page.Rows.Select(row => new { id = $"{row}", title = "Parcels", type = "Feature Service" }),
            }),
        ["AdminServices"] = Catalog(
            async host => ToRows((await host.Client<HonuaAdminClient>().ListServicesAsync()).Select(service => service.ServiceName)),
            row => new { serviceName = $"{row}", layerCount = 1, enabledProtocols = Array.Empty<string>() }),
        ["AdminLayers"] = Catalog(
            async host => ToRows((await host.Client<HonuaAdminClient>().ListLayersAsync(ConnectionId, "roads")).Select(layer => $"{layer.LayerId}")),
            row => new { layerId = row, layerName = "roads", serviceName = "roads" }),
        ["AlertRuleEvents"] = new(
            async host => ToRows(await host.Client<HonuaAdminClient>()
                .StreamAlertRuleEventsAsync(new AlertRuleEventStreamRequest { RuleId = 44 }).Select(item => $"{item.EventId}").ToListAsync()),
            request => request.Number("before", 1),
            (_, page) => new { success = true, data = new { ruleId = 44, items = Alerts(page), nextCursor = Token(page) } }),
        ["ObservabilityAlerts"] = new(
            async host => ToRows(await host.Client<HonuaAdminClient>()
                .StreamObservabilityAlertsAsync().Select(item => $"{item.EventId}").ToListAsync()),
            request => request.Number("cursor", 1),
            (_, page) => new { items = Alerts(page), nextCursor = Token(page) }),
        ["McpTools"] = new(
            async host => ToRows((await host.Client<HonuaMcpClient>().AsAIFunctionsAsync()).Select(function => function.Name)),
            request => request.Body.TryGetProperty("params", out var parameters) && parameters.TryGetProperty("cursor", out var cursor)
                ? int.Parse(cursor.GetString()!, CultureInfo.InvariantCulture)
                : 1,
            (request, page) => new
            {
                jsonrpc = "2.0",
                id = request.Body.GetProperty("id"),
                result = new { tools = page.Rows.Select(row => new { name = $"{row}" }), nextCursor = Token(page) },
            }),
    };

    private static PagedClient Linked(Func<RestClientHost, Task<IReadOnlyList<int>>> read) => new(
        read,
        PageParameter,
        (request, page) => Features(page, page.Next is null ? [] : [new { rel = "next", href = NextAddress(request, page) }]));

    private static PagedClient Catalog(Func<RestClientHost, Task<IReadOnlyList<int>>> read, Func<int, object> writeRow) => new(
        read,
        PageParameter,
        (request, page) => new
        {
            success = true,
            data = new
            {
                items = page.Rows.Select(writeRow),
                page = page.Next - 1 ?? PageParameter(request),
                pageSize = 1,
                total = page.TotalRows,
            },
        });

    private static int PageParameter(PageRequest request) => request.Number("page", 1);

    private static string? NextAddress(PageRequest request, ScriptedPage page)
        => page.Next is null ? null : new Uri(request.Address, $"?page={page.Next}").AbsoluteUri;

    private static string? Token(ScriptedPage page) => page.Next?.ToString(CultureInfo.InvariantCulture);

    private static object Features(ScriptedPage page, object[] links) => new { type = "FeatureCollection", features = GeoJson(page), links };

    private static IEnumerable<object> GeoJson(ScriptedPage page)
        => page.Rows.Select(row => new { type = "Feature", id = $"{row}", geometry = default(object), properties = new { } });

    private static IEnumerable<object> Alerts(ScriptedPage page) => page.Rows.Select(row => new
    {
        eventId = row,
        ruleId = 44,
        serviceId = "fleet",
        layerId = 0,
        objectId = row,
        triggerType = "enter",
        severity = "warning",
        occurredAt = "2026-11-01T00:00:00Z",
        incidentStatus = "active",
        lifecycleStatus = "open",
        resourceRef = "fleet/0/1",
    });

    private static async Task<IReadOnlyList<int>> RowsAsync<TPage>(IAsyncEnumerable<TPage> pages, Func<TPage, IEnumerable<string>> rowIds)
    {
        var ids = new List<string>();
        await foreach (var page in pages)
        {
            ids.AddRange(rowIds(page));
        }

        return ToRows(ids);
    }

    private static List<int> ToRows(IEnumerable<string> ids) => [.. ids.Select(id => int.Parse(id, CultureInfo.InvariantCulture))];
}
