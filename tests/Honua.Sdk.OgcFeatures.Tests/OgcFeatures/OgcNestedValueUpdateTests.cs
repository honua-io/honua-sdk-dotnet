// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.Json.Nodes;
using Honua.Sdk.Abstractions;
using Honua.Sdk.Abstractions.Features;
using Honua.Sdk.OgcFeatures.Tests.Fixtures;

namespace Honua.Sdk.OgcFeatures.Tests.OgcFeatures;

public sealed class OgcNestedValueUpdateTests
{
    [Theory]
    [InlineData("""{"height":2}""")]
    [InlineData("""{"height":2,"owner":{"name":"B"}}""")]
    [InlineData("""{"height":{"m":2}}""")]
    [InlineData("""{"owner":[{"name":null}]}""")]
    [InlineData("""{"owner":"nobody"}""")]
    [InlineData("{}")]
    [InlineData("[1,null]")]
    [InlineData("\"text\"")]
    public async Task Update_StoresExactlyTheNestedValueItSends(string value)
    {
        var server = new MergingServer("""{"details":{"height":1,"owner":{"name":"A","phone":"1"},"tags":["x"]},"status":"open"}""");

        var result = await UpdateAsync(server, "details", value);

        Assert.True(result.Succeeded, result.Error?.Message);
        AssertJson($$"""{"details":{{value}},"status":"open"}""", server.Properties);
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("""{"details":null}""")]
    [InlineData("""{"details":"text"}""")]
    [InlineData("""{"Details":{"old":true}}""")]
    public async Task Update_StoresTheNestedValueWhateverWasStored(string stored)
    {
        var server = new MergingServer(stored);

        await UpdateAsync(server, "details", """{"a":{"b":1}}""");

        AssertJson("""{"a":{"b":1}}""", server.Properties.Single().Value!);
    }

    [Fact]
    public async Task Update_WithoutANestedObject_ReadsNothing()
    {
        var server = new MergingServer("""{"status":"open"}""");

        await UpdateAsync(server, "status", "\"closed\"");

        Assert.Equal(["PATCH"], server.Requests);
    }

    [Fact]
    public async Task Update_OfAFeatureThatChangesAfterTheRead_IsBuiltFromTheNewVersion()
    {
        var server = new MergingServer("""{"details":{"old":1}}""");
        server.AfterRead = () =>
        {
            server.AfterRead = null;
            server.Store("""{"details":{"old":1,"added":2}}""");
        };

        var result = await UpdateAsync(server, "details", """{"new":3}""");

        Assert.True(result.Succeeded, result.Error?.Message);
        AssertJson("""{"details":{"new":3}}""", server.Properties);
        Assert.Equal(["GET", "PATCH", "GET", "PATCH"], server.Requests);
    }

    [Fact]
    public async Task Update_OfAFeatureThatKeepsChanging_IsRejectedAndLeavesTheOtherWrites()
    {
        var server = new MergingServer("{}");
        var version = 0;
        server.AfterRead = () => server.Store($$$"""{"details":{"version":{{{++version}}}}}""");

        var result = await UpdateAsync(server, "details", """{"new":3}""");

        Assert.Equal((FeatureEditOutcome.Rejected, 412), (result.Outcome, result.Error?.Code));
        AssertJson("""{"details":{"version":3}}""", server.Properties);
    }

    [Theory]
    [InlineData("""{"a":null}""")]
    [InlineData("""{"a":{"b":null}}""")]
    public async Task Update_WithANullInsideAnObject_IsRefusedBeforeAnythingIsSent(string value)
    {
        var server = new MergingServer("{}");

        await Assert.ThrowsAsync<NotSupportedException>(() => UpdateAsync(server, "details", value));

        Assert.Empty(server.Requests);
    }

    [Theory]
    [InlineData(HttpStatusCode.NotFound, FeatureEditOutcome.Rejected)]
    [InlineData(HttpStatusCode.Forbidden, FeatureEditOutcome.Rejected)]
    [InlineData(HttpStatusCode.TooManyRequests, FeatureEditOutcome.NotSent)]
    [InlineData(HttpStatusCode.BadGateway, FeatureEditOutcome.NotSent)]
    public async Task Update_WhoseReadIsRefused_NeverReportsAnUnknownWrite(HttpStatusCode status, FeatureEditOutcome expected)
    {
        var result = await UpdateAsync(new MergingServer("{}") { ReadStatus = status }, "details", """{"a":1}""");

        Assert.Equal((expected, (int)status), (result.Outcome, result.Error?.Code));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Update_WhoseReadLosesItsConnection_IsNotSent(bool callerCancels)
    {
        using var cancellation = new CancellationTokenSource();
        var server = new MergingServer("{}");
        server.AfterRead = () =>
        {
            if (callerCancels)
            {
                cancellation.Cancel();
            }

            throw new IOException("reset");
        };
        IHonuaFeatureEditClient client = TestHelpers.CreateOgcFeaturesClient(server.RespondAsync);
        var request = new FeatureEditRequest
        {
            Source = Source,
            RollbackOnFailure = false,
            Updates = [Update("status", "\"closed\""), Update("details", """{"a":1}""")],
        };

        var response = callerCancels
            ? (await Assert.ThrowsAsync<FeatureEditCanceledException>(() => client.ApplyEditsAsync(request, cancellation.Token))).Response
            : await client.ApplyEditsAsync(request, cancellation.Token);

        Assert.Equal(
            [FeatureEditOutcome.Succeeded, FeatureEditOutcome.NotSent],
            response.UpdateResults.Select(result => result.Outcome));
    }

    [Fact]
    public async Task Update_WhoseStoredFeatureIsOverTheSizeLimit_StopsReadingItAndIsNotSent()
    {
        using var stored = new CountedStream(new byte[1_000_000]);
        IHonuaFeatureEditClient client = TestHelpers.CreateOgcFeaturesClient(
            _ => Task.FromResult(new HttpResponseMessage { Content = new UnsizedContent(stored) }), new() { MaxResponseBytes = 1000 });

        var response = await client.ApplyEditsAsync(new FeatureEditRequest { Source = Source, Updates = [Update("details", """{"a":1}""")] });

        Assert.Equal(FeatureEditOutcome.NotSent, Assert.Single(response.UpdateResults).Outcome);
        Assert.InRange(stored.Served, 1, 100_000);
    }

    [Fact]
    public async Task Update_WhoseStoredFeatureIsCutOff_FailsWithoutSendingIt()
    {
        var requests = 0;
        IHonuaFeatureEditClient client = TestHelpers.CreateOgcFeaturesClient(_ =>
        {
            requests++;
            return Task.FromResult(new HttpResponseMessage { Content = new UnsizedContent(new CutOffStream()) });
        });

        var failure = await Assert.ThrowsAsync<HonuaHttpException>(() => client.ApplyEditsAsync(
            new FeatureEditRequest { Source = Source, Updates = [Update("details", """{"a":1}""")] }));

        Assert.False(failure.WriteMayHaveCommitted);
        Assert.Equal(1, requests);
    }

    private sealed class UnsizedContent(Stream body) : StreamContent(body)
    {
        protected override bool TryComputeLength(out long length)
        {
            length = 0;
            return false;
        }
    }

    private sealed class CountedStream(byte[] bytes) : MemoryStream(bytes)
    {
        public long Served { get; private set; }

        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            var read = await base.ReadAsync(buffer, cancellationToken);
            Served += read;
            return read;
        }
    }

    private sealed class CutOffStream : MemoryStream
    {
        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) => throw new IOException("reset");
    }

    private static FeatureSource Source => new() { CollectionId = "buildings" };

    private static FeatureEditFeature Update(string attribute, string value) => new()
    {
        ObjectId = 7,
        Attributes = new Dictionary<string, JsonElement> { [attribute] = JsonElement.Parse(value) },
    };

    private static async Task<FeatureEditResult> UpdateAsync(MergingServer server, string attribute, string value)
    {
        IHonuaFeatureEditClient client = TestHelpers.CreateOgcFeaturesClient(server.RespondAsync);
        var response = await client.ApplyEditsAsync(new FeatureEditRequest { Source = Source, Updates = [Update(attribute, value)] });
        return Assert.Single(response.UpdateResults);
    }

    private static void AssertJson(string expected, JsonNode actual)
        => Assert.True(JsonNode.DeepEquals(JsonNode.Parse(expected), actual), actual.ToJsonString());

    // Applies RFC 7396 merge patches, matches property names in any case and refuses a patch for an older version.
    private sealed class MergingServer(string properties)
    {
        private int _version;

        public JsonObject Properties { get; private set; } = Parse(properties);

        public List<string> Requests { get; } = [];

        public Action? AfterRead { get; set; }

        public HttpStatusCode ReadStatus { get; init; } = HttpStatusCode.OK;

        public void Store(string properties)
        {
            Properties = Parse(properties);
            _version++;
        }

        public async Task<HttpResponseMessage> RespondAsync(HttpRequestMessage request)
        {
            Requests.Add(request.Method.Method);
            if (request.Method == HttpMethod.Get)
            {
                return Read();
            }

            if (request.Headers.IfMatch.SingleOrDefault() is { } expected && !expected.Equals(Version))
            {
                return new HttpResponseMessage(HttpStatusCode.PreconditionFailed);
            }

            var patch = JsonNode.Parse(await request.Content!.ReadAsStringAsync())!["properties"]!.AsObject();
            Store(Merge(Properties, patch).ToJsonString());
            return TestHelpers.CreateNoContentResponse();
        }

        private static JsonObject Parse(string json)
            => JsonNode.Parse(json, new JsonNodeOptions { PropertyNameCaseInsensitive = true })!.AsObject();

        private EntityTagHeaderValue Version => new($"\"{_version}\"");

        private HttpResponseMessage Read()
        {
            if (ReadStatus != HttpStatusCode.OK)
            {
                return new HttpResponseMessage(ReadStatus);
            }

            var response = TestHelpers.CreateRawJsonResponse(
                $$"""{"type":"Feature","id":7,"geometry":null,"properties":{{Properties.ToJsonString()}}}""");
            response.Headers.ETag = Version;
            AfterRead?.Invoke();
            return response;
        }

        private static JsonObject Merge(JsonNode? target, JsonObject patch)
        {
            var merged = target is JsonObject stored ? stored.DeepClone().AsObject() : [];
            foreach (var (name, value) in patch)
            {
                if (value is null)
                {
                    merged.Remove(name);
                }
                else
                {
                    merged[name] = value is JsonObject nested ? Merge(merged[name], nested) : value.DeepClone();
                }
            }

            return merged;
        }
    }
}
