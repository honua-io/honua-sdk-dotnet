// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Text.Json;
using Honua.Sdk.GeoServices.FeatureServer.Models;
using Honua.Sdk.Offline;
using Honua.Sdk.Offline.Abstractions;

namespace Honua.Sdk.ProtocolIntegration.Tests;

// Kept under AheadOfPackage because the installed-package certification consumer compiles only
// top-level files in this project, and it does not reference the offline package.
[Collection(ProtocolIntegrationCollection.Name)]
[Trait("Category", "ProtocolIntegration")]
[Trait("Mutation", "Destructive")]
public sealed class ReplicaSyncProtocolIntegrationTests(ProtocolIntegrationFixture fixture)
{
    private readonly ProtocolIntegrationFixture _fixture = fixture;

    private ProtocolIntegrationOptions Options => _fixture.Options;

    [ProtocolIntegrationFact(ProtocolIntegrationRequiredFixture.FeatureServerEditEntitlement)]
    public Task Synchronize_DownloadsTheChangesOfAnotherUser()
        => WithChangesOfAnotherUserAsync(async (replica, changes, cancellationToken) =>
        {
            using var http = CreateHttpClient(new SocketsHttpHandler());
            var client = new ReplicaSyncClient(http);

            var extracted = await client.ExtractChangesAsync(Options.ServiceName, replica.ReplicaId, $"{replica.ServerGen}", cancellationToken);
            var downloaded = await client.SynchronizeReplicaAsync(Options.ServiceName, replica.ReplicaId, replica.ServerGen, cancellationToken: cancellationToken);
            var later = await client.SynchronizeReplicaAsync(Options.ServiceName, replica.ReplicaId, downloaded.ServerGen, cancellationToken: cancellationToken);
            var laterExtract = await client.ExtractChangesAsync(Options.ServiceName, replica.ReplicaId, $"{downloaded.ServerGen}", cancellationToken);

            AssertHolds(changes, extracted.LayerChanges);
            AssertHolds(changes, downloaded.LayerChanges);
            Assert.True(downloaded.ServerGen > replica.ServerGen);
            Assert.All([.. later.LayerChanges, .. laterExtract.LayerChanges], layer => Assert.Equal((0, 0, 0), (ReadIds(layer.AddFeaturesJson).Length, ReadIds(layer.UpdateFeaturesJson).Length, layer.DeleteIds?.Count ?? 0)));
        });

    [ProtocolIntegrationFact(ProtocolIntegrationRequiredFixture.FeatureServerEditEntitlement)]
    public Task Synchronize_AfterALostReply_DownloadsTheSameChangesAgain()
        => WithChangesOfAnotherUserAsync(async (replica, changes, cancellationToken) =>
        {
            using var http = CreateHttpClient(new LostFirstReplyHandler());
            var client = new ReplicaSyncClient(http);

            await Assert.ThrowsAnyAsync<Exception>(() => client.SynchronizeReplicaAsync(
                Options.ServiceName, replica.ReplicaId, replica.ServerGen, cancellationToken: cancellationToken));
            var downloaded = await client.SynchronizeReplicaAsync(
                Options.ServiceName, replica.ReplicaId, replica.ServerGen, cancellationToken: cancellationToken);

            AssertHolds(changes, downloaded.LayerChanges);
        });

    private async Task WithChangesOfAnotherUserAsync(Func<CreateReplicaResult, Changes, CancellationToken, Task> check)
    {
        using var timeout = _fixture.CreateTimeoutScope(TimeSpan.FromSeconds(90));
        using var http = CreateHttpClient(new SocketsHttpHandler());
        var client = new ReplicaSyncClient(http);
        var updated = await AddAsync(timeout.Token);
        var deleted = await AddAsync(timeout.Token);
        var replica = await client.CreateReplicaAsync(Options.ServiceName, $"live-{Guid.NewGuid():N}", [Options.LayerId], timeout.Token);
        long? added = null;
        try
        {
            added = await AddAsync(timeout.Token);
            await UpdateAsync(updated, timeout.Token);
            await DeleteAsync(deleted, timeout.Token);

            await check(replica, new Changes(added.Value, updated, deleted), timeout.Token);
        }
        finally
        {
            await client.UnRegisterReplicaAsync(Options.ServiceName, replica.ReplicaId, CancellationToken.None);
            await DeleteAsync(updated, CancellationToken.None);
            if (added is { } objectId)
            {
                await DeleteAsync(objectId, CancellationToken.None);
            }
        }
    }

    private async Task<long> AddAsync(CancellationToken cancellationToken)
    {
        var feature = new FeatureServerFeature
        {
            Attributes = ReadAttributes(Options.FeatureServerEditAddAttributesJson),
            Geometry = JsonElement.Parse(Options.FeatureServerEditGeometryJson ?? """{"x":-157.8,"y":21.3,"spatialReference":{"wkid":4326}}"""),
        };
        var response = await _fixture.FeatureServerEditClient.AddFeaturesAsync(
            Options.ServiceName, Options.LayerId, [feature], cancellationToken: cancellationToken);
        return Assert.Single(response.AddResults).ObjectId!.Value;
    }

    private async Task UpdateAsync(long objectId, CancellationToken cancellationToken)
    {
        var attributes = ReadAttributes(Options.FeatureServerEditUpdateAttributesJson);
        attributes["objectid"] = JsonSerializer.SerializeToElement(objectId);
        var response = await _fixture.FeatureServerEditClient.UpdateFeaturesAsync(
            Options.ServiceName, Options.LayerId, [new FeatureServerFeature { Attributes = attributes }], cancellationToken: cancellationToken);
        Assert.True(Assert.Single(response.UpdateResults).Success);
    }

    private async Task DeleteAsync(long objectId, CancellationToken cancellationToken)
        => await _fixture.FeatureServerEditClient.DeleteFeaturesAsync(
            Options.ServiceName, Options.LayerId, [objectId], cancellationToken: cancellationToken);

    private static void AssertHolds(Changes changes, IReadOnlyList<LayerChangeSet> layers)
    {
        var layer = Assert.Single(layers);
        Assert.Equal([changes.Added], ReadIds(layer.AddFeaturesJson));
        Assert.Equal([changes.Updated], ReadIds(layer.UpdateFeaturesJson));
        Assert.Equal([changes.Deleted], layer.DeleteIds!);
    }

    private static long[] ReadIds(IReadOnlyList<string>? features)
        => [.. (features ?? []).Select(feature => JsonElement.Parse(feature).GetProperty("attributes").EnumerateObject()
            .Single(attribute => attribute.Name.Equals("objectid", StringComparison.OrdinalIgnoreCase)).Value.GetInt64())];

    private static Dictionary<string, JsonElement> ReadAttributes(string? json)
        => JsonElement.Parse(json ?? throw new InvalidOperationException("The edit attribute settings are required."))
            .EnumerateObject()
            .ToDictionary(property => property.Name, property => property.Value);

    private HttpClient CreateHttpClient(HttpMessageHandler handler)
    {
        var http = new HttpClient(handler) { BaseAddress = _fixture.BaseUri };
        http.DefaultRequestHeaders.Add("X-API-Key", Options.ApiKey);
        return http;
    }

    private sealed record Changes(long Added, long Updated, long Deleted);

    /// <summary>Lets the server finish the first request, then loses its reply.</summary>
    private sealed class LostFirstReplyHandler() : DelegatingHandler(new SocketsHttpHandler())
    {
        private int _requests;

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var response = await base.SendAsync(request, cancellationToken);
            if (Interlocked.Increment(ref _requests) > 1)
            {
                return response;
            }

            using (response)
            {
                response.EnsureSuccessStatusCode();
                await response.Content.ReadAsByteArrayAsync(cancellationToken);
            }

            throw new HttpIOException(HttpRequestError.ResponseEnded, "The reply was lost.");
        }
    }
}
