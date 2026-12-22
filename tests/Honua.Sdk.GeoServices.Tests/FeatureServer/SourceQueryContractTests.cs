// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Text.Json;
using System.Text.Json.Serialization;
using Honua.Sdk.Abstractions.Features;
using Honua.Sdk.GeoServices.Tests.Fixtures;

namespace Honua.Sdk.GeoServices.Tests.FeatureServer;

public sealed class SourceQueryContractTests
{
    [Theory]
    [InlineData("features")]
    [InlineData("ids")]
    public async Task QueryAll_RespectsServerCapOffsetAndTotalLimit(string mode)
    {
        var paging = ReadContract().GetProperty("paging");
        var ids = paging.GetProperty("ids").EnumerateArray().Select(item => item.GetInt64()).ToArray();
        var cap = paging.GetProperty("serverCap").GetInt32();

        foreach (var scenario in paging.GetProperty("cases").EnumerateArray())
        {
            var calls = 0;
            var source = CreateSource(request =>
            {
                calls++;
                var parameters = System.Web.HttpUtility.ParseQueryString(request.RequestUri!.Query);
                Assert.Equal(mode == "ids", parameters["returnIdsOnly"] == "true");
                var offset = int.Parse(parameters["resultOffset"] ?? "0", System.Globalization.CultureInfo.InvariantCulture);
                return Page(ids, (offset, cap), mode);
            });
            var query = new SourceQuery
            {
                Offset = scenario.GetProperty("offset").GetInt32(),
                Limit = scenario.GetProperty("limit").Deserialize<int?>(),
                ReturnIdsOnly = mode == "ids"
            };

            var result = await source.QueryAllAsync(query);

            var expected = scenario.GetProperty("expectedIds").EnumerateArray().Select(id => id.GetInt64()).ToArray();
            AssertPage(mode, result, expected);
            Assert.Equal(query.Limit == 0 ? 0 : Math.Max(1, (expected.Length + cap - 1) / cap), calls);
            Assert.Equal(query.Limit != 0 && query.Offset + expected.Length < ids.Length, result.HasMoreResults);
        }
    }

    [Fact]
    public async Task QueryAll_RetainsExtentAndZeroCount()
    {
        var extent = ReadContract().GetProperty("extent");
        var source = CreateSource(request => request.RequestUri!.Query.Contains("returnExtentOnly=true", StringComparison.Ordinal)
            ? JsonSerializer.Serialize(new { extent, count = 3 })
            : """{"count":0}""");

        var bounds = await source.QueryAllAsync(new SourceQuery { ReturnExtentOnly = true });
        var count = await source.QueryAllAsync(new SourceQuery { ReturnCountOnly = true });

        Assert.NotNull(bounds.Extent);
        Assert.Equal(extent.GetProperty("xmin").GetDouble(), bounds.Extent.MinX);
        Assert.Equal(extent.GetProperty("ymin").GetDouble(), bounds.Extent.MinY);
        Assert.Equal(extent.GetProperty("xmax").GetDouble(), bounds.Extent.MaxX);
        Assert.Equal(extent.GetProperty("ymax").GetDouble(), bounds.Extent.MaxY);
        Assert.Equal(3, bounds.NumberMatched);
        Assert.Equal(bounds.Extent, bounds.Project(SourceResultContext.Default.String).Extent);
        Assert.Equal(0, count.NumberMatched);
        Assert.Null(count.Extent);
    }

    private static void AssertPage(string mode, FeatureQueryResult result, long[] expected)
    {
        if (mode == "ids")
        {
            Assert.Empty(result.Features);
            Assert.Equal(expected, result.ObjectIds);
            Assert.Equal(expected, result.Project(SourceResultContext.Default.String).ObjectIds);
        }
        else
        {
            Assert.Empty(result.ObjectIds);
            Assert.Equal(expected.Length, result.NumberReturned);
            Assert.Equal(expected, result.Features.Select(row => row.Attributes["OBJECTID"].GetInt64()));
        }

        if (expected.Length > 0)
        {
            Assert.Equal("OBJECTID", result.ObjectIdFieldName);
        }
    }

    private static string Page(long[] ids, (int Offset, int Cap) window, string mode)
    {
        var rows = ids.Skip(window.Offset).Take(window.Cap).ToArray();
        return JsonSerializer.Serialize(new
        {
            objectIdFieldName = "OBJECTID",
            exceededTransferLimit = window.Offset + rows.Length < ids.Length,
            objectIds = mode == "ids" ? rows : null,
            features = mode == "features" ? rows.Select(id => new { attributes = new { OBJECTID = id } }) : null
        });
    }

    private static IHonuaSource CreateSource(Func<HttpRequestMessage, string> respond)
    {
        var client = TestHelpers.CreateFeatureServerClient(request =>
            Task.FromResult(TestHelpers.CreateRawJsonResponse(respond(request))));
        return new HonuaSource(new SourceDescriptor
        {
            Id = "parks/0",
            Protocol = FeatureProtocolIds.GeoServicesFeatureService,
            Locator = new SourceLocator { ServiceId = "parks", LayerId = 0 }
        }, client);
    }

    private static JsonElement ReadContract()
    {
        var path = Path.Join(AppContext.BaseDirectory, "Fixtures", "sdk-contract", "behavior.v1.json");
        using var json = JsonDocument.Parse(File.ReadAllText(path));
        Assert.Equal(1, json.RootElement.GetProperty("schemaVersion").GetInt32());
        return json.RootElement.Clone();
    }
}

[JsonSerializable(typeof(string))]
internal sealed partial class SourceResultContext : JsonSerializerContext;
