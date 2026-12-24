// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Web;
using Xunit;

namespace Honua.Sdk.MetaSmoke.Tests;

/// <summary>A GeoServices REST layer of named parks that can be out of reach and can refuse edits.</summary>
internal sealed class ParkServer : HttpMessageHandler
{
    private readonly Dictionary<string, string> _editResults = [];
    private readonly HashSet<string> _runningKeys = [];

    private const string LayerInfo = """{ "id": 0, "objectIdField": "OBJECTID", "capabilities": "Query,Create,Update,Delete" }""";

    public SortedDictionary<long, string> Parks { get; } = new() { [42] = "server name" };

    public Func<CancellationToken, Task<HttpResponseMessage>>? Outage { get; set; }

    public bool RefusesEdits { get; set; }

    public bool LosesRepliesToEdits { get; set; }

    public Func<CancellationToken, Task<HttpResponseMessage>>? AfterLostReply { get; set; }

    /// <summary>The first request with a key gets no reply, and every later one hears that the first still runs.</summary>
    public bool EditsKeepRunning { get; set; }

    public int AppliedEdits { get; private set; }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var response = Outage is { } fail
            ? await fail(cancellationToken)
            : CreateJson(await AnswerAsync(request, cancellationToken));
        response.RequestMessage = request;
        return response;
    }

    private async Task<string> AnswerAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var path = request.RequestUri!.AbsolutePath;
        if (path.EndsWith("/applyEdits", StringComparison.Ordinal))
        {
            var key = Assert.Single(request.Headers.GetValues("Idempotency-Key"));
            if (EditsKeepRunning)
            {
                return _runningKeys.Add(key)
                    ? throw new HttpRequestException(HttpRequestError.ResponseEnded, "The response ended prematurely.")
                    : """{ "error": { "code": 409, "message": "A request with this key is still running." } }""";
            }

            if (!_editResults.TryGetValue(key, out var result))
            {
                result = _editResults[key] = ApplyEdits(await request.Content!.ReadAsStringAsync(cancellationToken));
            }

            if (!LosesRepliesToEdits)
            {
                return result;
            }

            Outage = AfterLostReply;
            throw new HttpRequestException(HttpRequestError.ResponseEnded, "The response ended prematurely.");
        }

        return path.EndsWith("/query", StringComparison.Ordinal) ? QueryParks(request.RequestUri) : LayerInfo;
    }

    private string ApplyEdits(string body)
    {
        var form = HttpUtility.ParseQueryString(body);
        return JsonSerializer.Serialize(new
        {
            addResults = ReadParks(form["adds"]).Select(park => Apply(Parks.Keys.Last() + 1, park.Name)).ToArray(),
            updateResults = ReadParks(form["updates"]).Select(park => Apply(park.Id, park.Name)).ToArray(),
            deleteResults = JsonSerializer.Deserialize<long[]>($"[{form["deletes"]?.Trim('[', ']')}]")!.Select(Delete).ToArray(),
        });
    }

    private string QueryParks(Uri address)
    {
        var offset = int.Parse(HttpUtility.ParseQueryString(address.Query)["resultOffset"] ?? "0", CultureInfo.InvariantCulture);
        return JsonSerializer.Serialize(new
        {
            objectIdFieldName = "OBJECTID",
            features = Parks.Skip(offset).Select(park => new { attributes = new { OBJECTID = park.Key, name = park.Value } }),
        });
    }

    private object Apply(long id, string name)
    {
        if (RefusesEdits)
        {
            return new { objectId = id, success = false, error = new { code = 1006, description = "The value is not allowed." } };
        }

        AppliedEdits++;
        Parks[id] = name;
        return new { objectId = id, success = true };
    }

    private object Delete(long id)
    {
        AppliedEdits++;
        return new { objectId = id, success = Parks.Remove(id) };
    }

    private static (long Id, string Name)[] ReadParks(string? json)
    {
        using var parks = JsonDocument.Parse(json ?? "[]");
        return parks.RootElement.EnumerateArray()
            .Select(park => park.GetProperty("attributes"))
            .Select(park => (park.TryGetProperty("OBJECTID", out var id) ? id.GetInt64() : 0, park.GetProperty("name").GetString()!))
            .ToArray();
    }

    private static HttpResponseMessage CreateJson(string body) => new(HttpStatusCode.OK)
    {
        Content = new StringContent(body, Encoding.UTF8, "application/json"),
    };
}
