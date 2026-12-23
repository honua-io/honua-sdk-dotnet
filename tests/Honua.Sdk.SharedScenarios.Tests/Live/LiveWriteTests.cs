using System.Text;
using Honua.Sdk.OgcFeatures.OData.Models;
using Honua.Sdk.OgcFeatures.Wfs;
using Honua.Sdk.OgcFeatures.Wfs.Models;
using Honua.Sdk.SharedScenarios.Tests.Reading;
using Honua.Sdk.SharedScenarios.Tests.Scenarios;
using Honua.Sdk.SharedScenarios.Tests.Suite;

namespace Honua.Sdk.SharedScenarios.Tests.Live;

/// <summary>Writes to a layer that the test creates, and reads every write back over a second protocol.</summary>
[Collection(LiveServerCollection.Name)]
[Trait("Category", "Live")]
public sealed class LiveWriteTests(LiveServer server) : IAsyncLifetime
{
    private const string Grpc = FeatureProtocolIds.Grpc;
    private const string GeoServices = FeatureProtocolIds.GeoServicesFeatureService;
    private const string OgcFeatures = FeatureProtocolIds.OgcFeatures;
    private const string Wfs = FeatureProtocolIds.Wfs;
    private const long MissingId = 999_999_999;

    private DisposableLayer? _layer;

    private PublishedLayer Layer => _layer!.Names;

    public async Task InitializeAsync()
    {
        using var timeout = LiveServer.CreateTimeout();
        _layer = await DisposableLayer.CreateAsync(server, timeout.Token);
    }

    public Task DisposeAsync() => _layer?.DisposeAsync().AsTask() ?? Task.CompletedTask;

    [LiveTheory]
    [InlineData(Grpc)]
    [InlineData(GeoServices)]
    [InlineData(OgcFeatures)]
    [InlineData(Wfs)]
    public async Task Add_StoresAttributesAndGeometry(string protocol)
    {
        var receipt = await EditAsync(protocol, request => request with
        {
            Adds = [NewPoint(protocol, ("name", "Kāneʻohe"), ("status", "new"), ("amount", 0.1), ("priority", 7))]
        });

        Assert.True(Assert.Single(receipt.AddResults).Succeeded, receipt.Error?.Message);
        var added = (await ReadElsewhereAsync(protocol)).Single(row => Text(row, "status") == "new");
        Assert.Equal("Kāneʻohe", Text(added, "name"));
        Assert.Equal(0.1, added.Attributes["amount"].GetDouble());
        Assert.Equal(7, added.Attributes["priority"].GetInt32());
        Assert.NotNull(added.Geometry);
    }

    [LiveTheory]
    [InlineData(Grpc)]
    [InlineData(GeoServices)]
    [InlineData(OgcFeatures)]
    [InlineData(Wfs)]
    public async Task UpdateOfOneField_LeavesTheRestUnchanged(string protocol)
    {
        var before = await ReadOneElsewhereAsync(protocol);

        await UpdateAsync(protocol, new FeatureEditFeature
        {
            ObjectId = Rows.IdOf(before),
            Attributes = Json.Fields(("status", "closed"))
        });

        var after = await ReadOneElsewhereAsync(protocol);
        var expected = new Dictionary<string, JsonElement>(before.Attributes) { ["status"] = Json.From("closed") };
        Assert.Equal(TextOf(expected), TextOf(after.Attributes));
        Assert.Equal(before.Geometry?.GetRawText(), after.Geometry?.GetRawText());
    }

    [LiveTheory]
    [InlineData(Grpc)]
    [InlineData(GeoServices)]
    [InlineData(OgcFeatures)]
    [InlineData(Wfs)]
    public async Task Delete_RemovesOnlyTheNamedFeature(string protocol)
    {
        var rows = await ReadElsewhereAsync(protocol);
        var deleted = Rows.IdOf(rows[0]);

        var receipt = await EditAsync(protocol, request => request with { DeleteObjectIds = [deleted] });

        Assert.True(Assert.Single(receipt.DeleteResults).Succeeded, receipt.Error?.Message);
        var remaining = await ReadElsewhereAsync(protocol);
        Assert.Equal(rows.Skip(1).Select(Rows.IdOf), remaining.Select(Rows.IdOf));
    }

    [LiveTheory]
    [InlineData(OgcFeatures)]
    [InlineData(Wfs)]
    public async Task UpdateWithNullGeometry_ClearsTheGeometry(string protocol)
    {
        var before = await ReadOneElsewhereAsync(protocol);

        await UpdateAsync(protocol, WithoutGeometry(before));

        var after = await ReadOneElsewhereAsync(protocol);
        Assert.True(after.Geometry is null or { ValueKind: JsonValueKind.Null });
        Assert.Equal(TextOf(before.Attributes), TextOf(after.Attributes));
    }

    [LiveTheory]
    [InlineData(Grpc)]
    [InlineData(GeoServices)]
    public async Task UpdateWithNullGeometry_OnAProtocolWithoutIt_IsNotSupported(string protocol)
    {
        var before = await ReadOneElsewhereAsync(protocol);

        await Assert.ThrowsAsync<NotSupportedException>(() => UpdateAsync(protocol, WithoutGeometry(before)));

        Assert.NotNull((await ReadOneElsewhereAsync(protocol)).Geometry);
    }

    [LiveTheory]
    [InlineData(Grpc)]
    [InlineData(GeoServices)]
    [InlineData(OgcFeatures)]
    [InlineData(Wfs)]
    public async Task JsonAndDecimalValues_KeepTheirValue(string protocol)
    {
        var document = Json.From(new { a = new object?[] { 1, null, "" }, b = 0.1 });
        var add = NewPoint(protocol, ("name", "four"), ("status", "new"), (DisposableLayer.Document, document), ("amount", 1234567.89));

        var receipt = await EditAsync(protocol, request => request with { Adds = [add] });

        Assert.True(Assert.Single(receipt.AddResults).Succeeded, receipt.AddResults[0].Error?.Message);
        var added = (await ReadElsewhereAsync(protocol)).Single(row => Text(row, "status") == "new");
        var stored = Json.Document(added.Attributes[DisposableLayer.Document]);
        Assert.True(JsonElement.DeepEquals(document, stored), $"The server stored {stored}.");
        Assert.Equal(1234567.89, added.Attributes["amount"].GetDouble());
    }

    [LiveTheory]
    [InlineData(GeoServices)]
    [InlineData(OgcFeatures)]
    public async Task BatchWithOneBadEdit_ReportsItAndKeepsTheGoodOnes(string protocol)
    {
        var rows = await ReadElsewhereAsync(protocol);

        var receipt = await SendBatchWithOneBadEditAsync(protocol, rows);

        Assert.False(receipt.Succeeded);
        Assert.True(receipt.UpdateResults[0].Succeeded, receipt.UpdateResults[0].Error?.ToString());
        Assert.False(receipt.UpdateResults[1].Succeeded);
        Assert.All(receipt.AddResults.Concat(receipt.DeleteResults), result => Assert.True(result.Succeeded, result.Error?.Message));
        var after = await ReadElsewhereAsync(protocol);
        Assert.Equal(["closed", "open", "new"], after.Select(row => Text(row, "status")));
    }

    // A WFS update that matches no feature has no receipt, so only the count tells that one of the two is missing.
    [LiveFact]
    public async Task WfsBatchWithAMissingFeature_KeepsTheGoodEditsAndConfirmsNoUpdate()
    {
        var rows = await ReadElsewhereAsync(Wfs);

        var receipt = await SendBatchWithOneBadEditAsync(Wfs, rows);

        Assert.All(receipt.UpdateResults, result => Assert.True(result.Error?.CommitUnknown));
        Assert.All(receipt.AddResults.Concat(receipt.DeleteResults), result => Assert.True(result.Succeeded, result.Error?.Message));
        Assert.Equal(["closed", "open", "new"], (await ReadElsewhereAsync(Wfs)).Select(row => Text(row, "status")));
    }

    // The server fails the whole gRPC call: https://github.com/honua-io/honua-server/issues/11963.
    [LiveFact]
    public async Task GrpcBatchWithOneBadEdit_IsRefusedAndChangesNothing()
    {
        var rows = await ReadElsewhereAsync(Grpc);

        await Assert.ThrowsAnyAsync<HonuaException>(() => SendBatchWithOneBadEditAsync(Grpc, rows));

        Assert.Equal(rows.Select(row => TextOf(row.Attributes)), (await ReadElsewhereAsync(Grpc)).Select(row => TextOf(row.Attributes)));
    }

    [LiveTheory]
    [InlineData(Grpc)]
    [InlineData(GeoServices)]
    public async Task RetryWithTheSameKey_AddsOneFeature(string protocol)
    {
        using var timeout = LiveServer.CreateTimeout();
        var client = (IHonuaIdempotentFeatureEditClient)server.Clients.ClientFor(protocol);
        var key = Guid.NewGuid().ToString();
        var request = new FeatureEditRequest { Source = Layer.SourceFor(protocol), Adds = [NewPoint(protocol, ("name", "four"), ("status", "new"))] };

        var first = await client.ApplyIdempotentEditsAsync(request, key, timeout.Token);
        var second = await client.ApplyIdempotentEditsAsync(request, key, timeout.Token);

        Assert.Equal(first.AddResults.Select(result => result.ObjectId), second.AddResults.Select(result => result.ObjectId));
        Assert.Single(await ReadElsewhereAsync(protocol), row => Text(row, "status") == "new");
    }

    [LiveTheory]
    [InlineData(OgcFeatures)]
    [InlineData(Wfs)]
    public void ProtocolWithoutKeys_OffersNoKeyedEdit(string protocol)
        => Assert.IsNotAssignableFrom<IHonuaIdempotentFeatureEditClient>(server.Clients.ClientFor(protocol));

    // The SDK cannot publish a layer that takes attachments, so this test adds its own feature to a published one.
    [LiveTheory]
    [InlineData(Grpc)]
    [InlineData(GeoServices)]
    public async Task Attachment_IsAddedReadAndDeleted(string protocol)
    {
        var add = await EditAsync(protocol, PublishedLayer.Editable, request => request with
        {
            Adds = [NewPoint(protocol, ("name", "with attachment"), ("status", "new"), ("priority", 1), ("amount", 1.5))]
        });
        var addResult = Assert.Single(add.AddResults);
        Assert.True(addResult.Succeeded, addResult.Error?.Message);
        var objectId = addResult.ObjectId!.Value;
        try
        {
            await AddReadAndDeleteAttachmentAsync(protocol, objectId);
        }
        finally
        {
            await EditAsync(protocol, PublishedLayer.Editable, request => request with { DeleteObjectIds = [objectId] });
        }
    }

    private async Task AddReadAndDeleteAttachmentAsync(string protocol, long objectId)
    {
        using var timeout = LiveServer.CreateTimeout();
        var client = (IHonuaFeatureAttachmentClient)server.Clients.ClientFor(protocol);
        var reader = (IHonuaFeatureAttachmentClient)server.Clients.ClientFor(Other(protocol));
        var payload = Encoding.UTF8.GetBytes("attachment content");
        using var content = new MemoryStream(payload);

        var added = await client.AddAttachmentAsync(new FeatureAttachmentAddRequest
        {
            Source = PublishedLayer.Editable.SourceFor(protocol),
            ObjectId = objectId,
            Name = "note.txt",
            ContentType = "text/plain",
            Content = content
        }, timeout.Token);

        Assert.True(added.Succeeded, added.Error?.Message);
        var list = new FeatureAttachmentListRequest { Source = PublishedLayer.Editable.SourceFor(Other(protocol)), ObjectId = objectId };
        var stored = Assert.Single(await reader.ListAttachmentsAsync(list, timeout.Token));
        Assert.Equal(("note.txt", (long?)payload.Length), (stored.Name, stored.Size));

        var deleted = await client.DeleteAttachmentAsync(new FeatureAttachmentDeleteRequest
        {
            Source = PublishedLayer.Editable.SourceFor(protocol),
            ObjectId = objectId,
            AttachmentId = added.AttachmentId!.Value
        }, timeout.Token);

        Assert.True(deleted.Succeeded, deleted.Error?.Message);
        Assert.Empty(await reader.ListAttachmentsAsync(list, timeout.Token));
    }

    [LiveTheory]
    [InlineData(OgcFeatures)]
    [InlineData(Wfs)]
    public async Task AttachmentOnAProtocolWithoutThem_IsNotSupported(string protocol)
    {
        var client = (IHonuaFeatureAttachmentClient)server.Clients.ClientFor(protocol);

        await Assert.ThrowsAsync<NotSupportedException>(() => client.ListAttachmentsAsync(
            new FeatureAttachmentListRequest { Source = Layer.SourceFor(protocol), ObjectId = 1 }));
    }

    [LiveFact]
    public async Task ODataUpdateWithAnOldETag_IsRefusedAndChangesNothing()
    {
        using var timeout = LiveServer.CreateTimeout();
        var key = ODataEntityKey.ForFeature(Layer.CollectionId, Rows.IdOf(await ReadOneElsewhereAsync(Wfs)));
        var original = await server.Clients.OData.GetEntityAsync(key, cancellationToken: timeout.Token);
        Assert.NotNull(original.ETag);

        await server.Clients.OData.PatchEntityAsync(key, Patch("planned", original.ETag), timeout.Token);
        var refusal = await Assert.ThrowsAnyAsync<HonuaException>(
            () => server.Clients.OData.PatchEntityAsync(key, Patch("closed", original.ETag), timeout.Token));

        Assert.Equal(412, refusal.HttpStatus);
        Assert.Equal("planned", Text(await ReadOneElsewhereAsync(Wfs), "status"));
    }

    [LiveFact]
    public async Task WfsTransaction_InsertsUpdatesAndDeletesTogether()
    {
        using var timeout = LiveServer.CreateTimeout();
        var rows = await ReadElsewhereAsync(Wfs);
        var type = Layer.SourceFor(Wfs).TypeName!;
        var schema = await server.Clients.Wfs.DescribeFeatureTypeAsync(type, timeout.Token);

        var response = await ((IHonuaWfsTransactionClient)server.Clients.Wfs).TransactionAsync(new WfsTransactionRequest
        {
            FeatureNamespacePrefix = type.Split(':')[0],
            FeatureNamespaceUri = schema.TargetNamespace!,
            Operations =
            [
                new WfsInsertOperation { TypeName = type, Properties = new Dictionary<string, JsonElement>(Json.Fields(("name", "four"), ("status", "new"))) },
                new WfsUpdateOperation { TypeName = type, ResourceId = $"{Layer.Service}.{Layer.Name}.{Rows.IdOf(rows[0])}", Properties = new Dictionary<string, JsonElement>(Json.Fields(("status", "closed"))) },
                new WfsDeleteOperation { TypeName = type, ResourceId = $"{Layer.Service}.{Layer.Name}.{Rows.IdOf(rows[1])}" }
            ]
        }, timeout.Token);

        Assert.Equal((1, 1, 1), (response.TotalInserted, response.TotalUpdated, response.TotalDeleted));
        Assert.Equal(["closed", "open", "new"], (await ReadElsewhereAsync(Wfs)).Select(row => Text(row, "status")));
    }

    private static string Other(string protocol) => protocol == GeoServices ? Grpc : GeoServices;

    private Task<FeatureEditResponse> EditAsync(string protocol, Func<FeatureEditRequest, FeatureEditRequest> describe)
        => EditAsync(protocol, Layer, describe);

    private async Task<FeatureEditResponse> EditAsync(
        string protocol, PublishedLayer layer, Func<FeatureEditRequest, FeatureEditRequest> describe)
    {
        using var timeout = LiveServer.CreateTimeout();
        var client = (IHonuaFeatureEditClient)server.Clients.ClientFor(protocol);
        return await client.ApplyEditsAsync(describe(new FeatureEditRequest { Source = layer.SourceFor(protocol) }), timeout.Token);
    }

    private Task<FeatureEditResponse> SendBatchWithOneBadEditAsync(string protocol, IReadOnlyList<FeatureRecord> rows)
        => EditAsync(protocol, request => request with
        {
            RollbackOnFailure = false,
            Adds = [NewPoint(protocol, ("name", "four"), ("status", "new"))],
            Updates = [Closing(Rows.IdOf(rows[0])), Closing(MissingId)],
            DeleteObjectIds = [Rows.IdOf(rows[1])]
        });

    private async Task UpdateAsync(string protocol, FeatureEditFeature update)
    {
        var receipt = await EditAsync(protocol, request => request with { Updates = [update] });
        var result = Assert.Single(receipt.UpdateResults);
        Assert.True(result.Succeeded, result.Error?.Message);
    }

    private async Task<FeatureRecord> ReadOneElsewhereAsync(string protocol) => (await ReadElsewhereAsync(protocol))[0];

    private async Task<IReadOnlyList<FeatureRecord>> ReadElsewhereAsync(string protocol)
    {
        using var timeout = LiveServer.CreateTimeout();
        var reader = (IHonuaFeatureQueryClient)server.Clients.ClientFor(Other(protocol));
        var query = new FeatureQueryRequest { Source = Layer.SourceFor(Other(protocol)), OrderBy = "objectid" };
        return (await Rows.CollectAsync(reader.QueryPagesAsync(query, timeout.Token))).Features;
    }

    // Each client takes the geometry format of its protocol.
    private static FeatureEditFeature NewPoint(string protocol, params (string Name, object? Value)[] fields) => new()
    {
        Attributes = Json.Fields(fields),
        Geometry = protocol is OgcFeatures or Wfs
            ? Json.From(new { type = "Point", coordinates = new[] { -157.5, 21.25 } })
            : Json.From(new { x = -157.5, y = 21.25, spatialReference = new { wkid = 4326 } })
    };

    private static FeatureEditFeature Closing(long objectId)
        => new() { ObjectId = objectId, Attributes = Json.Fields(("status", "closed")) };

    private static FeatureEditFeature WithoutGeometry(FeatureRecord row)
        => new() { ObjectId = Rows.IdOf(row), Geometry = Json.From<object?>(null) };

    private static ODataEntityWriteRequest Patch(string status, string? etag) => new()
    {
        Payload = Json.From(new { status }),
        Options = new ODataWriteOptions { IfMatch = etag }
    };

    private static string? Text(FeatureRecord row, string field) => row.Attributes[field].GetString();

    private static SortedDictionary<string, string> TextOf(IReadOnlyDictionary<string, JsonElement> attributes)
        => new(attributes.ToDictionary(field => field.Key, field => field.Value.GetRawText()));
}
