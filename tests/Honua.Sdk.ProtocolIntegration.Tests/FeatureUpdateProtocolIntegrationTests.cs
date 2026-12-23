// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Globalization;
using System.Text.Json;
using Honua.Sdk.Abstractions.Features;

namespace Honua.Sdk.ProtocolIntegration.Tests;

[Collection(ProtocolIntegrationCollection.Name)]
[Trait("Category", "ProtocolIntegration")]
[Trait("Mutation", "Destructive")]
public sealed class FeatureUpdateProtocolIntegrationTests(ProtocolIntegrationFixture fixture)
{
    private readonly ProtocolIntegrationFixture _fixture = fixture;

    private ProtocolIntegrationOptions Options => _fixture.Options;

    private FeatureSource ServiceLayer => new() { ServiceId = Options.ServiceName, LayerId = Options.LayerId };

    private FeatureSource Collection => new() { CollectionId = Options.OgcCollectionId };

    private FeatureSource FeatureType => new() { TypeName = Options.WfsTypeName };

    [ProtocolIntegrationFact(true, ProtocolIntegrationRequiredFixture.FeatureServerEditEntitlement)]
    public Task GrpcUpdateOfOneField_LeavesTheRestUnchanged()
        => AssertUpdateChangesOneFieldAsync((IHonuaFeatureEditClient)_fixture.GrpcClient, ServiceLayer);

    [ProtocolIntegrationFact(true, ProtocolIntegrationRequiredFixture.FeatureServerEditEntitlement)]
    public Task FeatureServerUpdateOfOneField_LeavesTheRestUnchanged()
        => AssertUpdateChangesOneFieldAsync((IHonuaFeatureEditClient)_fixture.FeatureServerClient, ServiceLayer);

    [ProtocolIntegrationFact(true, ProtocolIntegrationRequiredFixture.FeatureServerEditEntitlement)]
    public Task OgcFeaturesUpdateOfOneField_LeavesTheRestUnchanged()
        => AssertUpdateChangesOneFieldAsync((IHonuaFeatureEditClient)_fixture.OgcFeaturesClient, Collection);

    [ProtocolIntegrationFact(true, ProtocolIntegrationRequiredFixture.FeatureServerEditEntitlement)]
    public Task WfsUpdateOfOneField_LeavesTheRestUnchanged()
        => AssertUpdateChangesOneFieldAsync((IHonuaFeatureEditClient)_fixture.WfsClient, FeatureType);

    [ProtocolIntegrationFact(true, ProtocolIntegrationRequiredFixture.FeatureServerEditEntitlement)]
    public Task OgcFeaturesUpdateWithNullGeometry_ClearsTheStoredGeometry()
        => AssertUpdateClearsGeometryAsync((IHonuaFeatureEditClient)_fixture.OgcFeaturesClient, Collection);

    [ProtocolIntegrationFact(true, ProtocolIntegrationRequiredFixture.FeatureServerEditEntitlement)]
    public Task WfsUpdateWithNullGeometry_ClearsTheStoredGeometry()
        => AssertUpdateClearsGeometryAsync((IHonuaFeatureEditClient)_fixture.WfsClient, FeatureType);

    private Task AssertUpdateClearsGeometryAsync(IHonuaFeatureEditClient client, FeatureSource source)
        => WithTemporaryFeatureAsync(async (objectId, cancellationToken) =>
        {
            var before = await ReadAsync(objectId, cancellationToken);
            Assert.Equal(JsonValueKind.Object, before.Geometry?.ValueKind);

            await UpdateAsync(
                client,
                source,
                new FeatureEditFeature { ObjectId = objectId, Geometry = JsonElement.Parse("null") },
                cancellationToken);

            var after = await ReadAsync(objectId, cancellationToken);
            Assert.True(after.Geometry is null or { ValueKind: JsonValueKind.Null });
            Assert.Equal(before.Attributes, after.Attributes);
        });

    private Task AssertUpdateChangesOneFieldAsync(IHonuaFeatureEditClient client, FeatureSource source)
        => WithTemporaryFeatureAsync(async (objectId, cancellationToken) =>
        {
            var (field, value) = ReadObject(Options.FeatureServerEditUpdateAttributesJson).First();
            var before = await ReadAsync(objectId, cancellationToken);
            Assert.NotEqual(value.GetRawText(), before.Attributes[field]);
            Assert.Equal(JsonValueKind.Object, before.Geometry?.ValueKind);

            await UpdateAsync(
                client,
                source,
                new FeatureEditFeature { ObjectId = objectId, Attributes = new Dictionary<string, JsonElement> { [field] = value } },
                cancellationToken);

            var after = await ReadAsync(objectId, cancellationToken);
            Assert.Equal(new Dictionary<string, string>(before.Attributes) { [field] = value.GetRawText() }, after.Attributes);
            Assert.Equal(before.Geometry?.GetRawText(), after.Geometry?.GetRawText());
        });

    private async Task WithTemporaryFeatureAsync(Func<long, CancellationToken, Task> check)
    {
        using var timeout = _fixture.CreateTimeoutScope(TimeSpan.FromSeconds(90));
        var featureServer = (IHonuaFeatureEditClient)_fixture.FeatureServerClient;
        var created = await featureServer.ApplyEditsAsync(
            new FeatureEditRequest
            {
                Source = ServiceLayer,
                Adds =
                [
                    new FeatureEditFeature
                    {
                        Attributes = ReadObject(Options.FeatureServerEditAddAttributesJson),
                        Geometry = JsonElement.Parse(Options.FeatureServerEditGeometryJson ?? """{"x":-157.8,"y":21.3,"spatialReference":{"wkid":4326}}"""),
                    },
                ],
            },
            timeout.Token);
        var added = Assert.Single(created.AddResults);
        Assert.True(added.Succeeded, added.Error?.Message);
        var objectId = added.ObjectId!.Value;

        try
        {
            await check(objectId, timeout.Token);
        }
        finally
        {
            await featureServer.ApplyEditsAsync(
                new FeatureEditRequest { Source = ServiceLayer, DeleteObjectIds = [objectId] }, CancellationToken.None);
        }
    }

    private static async Task UpdateAsync(
        IHonuaFeatureEditClient client, FeatureSource source, FeatureEditFeature update, CancellationToken cancellationToken)
    {
        var response = await client.ApplyEditsAsync(new FeatureEditRequest { Source = source, Updates = [update] }, cancellationToken);
        var result = Assert.Single(response.UpdateResults);
        Assert.True(result.Succeeded, result.Error?.Message);
    }

    private async Task<StoredFeature> ReadAsync(long objectId, CancellationToken cancellationToken)
    {
        var item = await _fixture.OgcFeaturesClient.GetItemAsync(
            Options.OgcCollectionId, objectId.ToString(CultureInfo.InvariantCulture), cancellationToken);
        return new StoredFeature(item.Properties!.ToDictionary(entry => entry.Key, entry => entry.Value.GetRawText()), item.Geometry);
    }

    private static Dictionary<string, JsonElement> ReadObject(string? json)
        => JsonElement.Parse(json ?? throw new InvalidOperationException("The edit attribute settings are required."))
            .EnumerateObject()
            .ToDictionary(property => property.Name, property => property.Value);

    private sealed record StoredFeature(Dictionary<string, string> Attributes, JsonElement? Geometry);
}
