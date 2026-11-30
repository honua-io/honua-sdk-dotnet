// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Net;
using Honua.Sdk.GeoServices.FeatureServer.Models;
using Honua.Sdk.GeoServices.Portal;
using Honua.Sdk.GeoServices.Portal.Exceptions;
using Honua.Sdk.GeoServices.Portal.Models;

namespace Honua.Sdk.ProtocolIntegration.Tests;

/// <summary>
/// Opt-in live proof for the Portal facade client against a Honua server seeded with
/// <c>tests/seed/portal-compat.yaml</c> (see <c>docs/gis/PORTAL_FACADE_SEED_CONTRACT.md</c> in honua-server).
/// </summary>
[Collection(ProtocolIntegrationCollection.Name)]
public sealed class PortalProtocolIntegrationTests(ProtocolIntegrationFixture fixture)
{
    private const long MinUnixMilliseconds = 1_000_000_000_000L;

    [ProtocolIntegrationFact(requiredFixture: ProtocolIntegrationRequiredFixture.Portal)]
    public async Task PortalFacade_DiscoversSeededTiersAndQueriesFeatureServerEndToEnd()
    {
        using var timeout = fixture.CreateTimeoutScope();
        var portal = fixture.PortalClient;

        PortalInfo info;
        try
        {
            info = await portal.GetInfoAsync(timeout.Token);
        }
        catch (HonuaPortalException ex) when (ex.StatusCode == HttpStatusCode.NotFound && !fixture.Options.PortalRequired)
        {
            return;
        }

        Assert.NotNull(info.AuthInfo);
        Assert.False(string.IsNullOrWhiteSpace(info.AuthInfo.TokenServicesUrl));

        var anonymousSelf = await portal.GetPortalSelfAsync(cancellationToken: timeout.Token);
        Assert.True(anonymousSelf.IsPortal);
        Assert.Null(anonymousSelf.User);

        var anonymousItems = await CollectAllItemsAsync(portal, timeout.Token);
        var publicItem = FindFeatureService(anonymousItems, "portal_public");
        Assert.NotNull(publicItem);
        Assert.Equal("public", publicItem.Access);
        Assert.Null(FindFeatureService(anonymousItems, "portal_org"));
        Assert.Null(FindFeatureService(anonymousItems, "portal_private"));

        var fetchedPublic = await portal.GetItemAsync(publicItem.Id, cancellationToken: timeout.Token);
        await VerifyFeatureServiceQueryAsync(portal, fetchedPublic, timeout.Token);

        if (!string.IsNullOrWhiteSpace(fixture.Options.PortalUsername) &&
            !string.IsNullOrWhiteSpace(fixture.Options.PortalPassword))
        {
            await VerifyAuthenticatedTierAsync(
                portal,
                fixture.Options.PortalUsername,
                fixture.Options.PortalPassword,
                "portal_org",
                "org",
                timeout.Token);
        }

        if (!string.IsNullOrWhiteSpace(fixture.Options.PortalAdminUsername) &&
            !string.IsNullOrWhiteSpace(fixture.Options.PortalAdminPassword))
        {
            await VerifyAuthenticatedTierAsync(
                portal,
                fixture.Options.PortalAdminUsername,
                fixture.Options.PortalAdminPassword,
                "portal_private",
                "private",
                timeout.Token);
        }
    }

    private static async Task VerifyAuthenticatedTierAsync(
        IHonuaPortalClient portal,
        string username,
        string password,
        string serviceName,
        string expectedAccess,
        CancellationToken cancellationToken)
    {
        var credential = await portal.GenerateTokenAsync(
            new PortalGenerateTokenRequest
            {
                Username = username,
                Password = password,
            },
            cancellationToken);

        Assert.False(string.IsNullOrWhiteSpace(credential.Token));
        Assert.True(credential.Expires >= MinUnixMilliseconds, "Expected Unix-millisecond token expiration.");

        var self = await portal.GetPortalSelfAsync(cancellationToken: cancellationToken);
        Assert.NotNull(self.User);

        var items = await CollectAllItemsAsync(portal, cancellationToken);
        var discovered = FindFeatureService(items, serviceName);
        Assert.NotNull(discovered);
        Assert.Equal(expectedAccess, discovered.Access);

        await VerifyFeatureServiceQueryAsync(portal, discovered, cancellationToken);
    }

    private static async Task VerifyFeatureServiceQueryAsync(
        IHonuaPortalClient portal,
        PortalSharingItem item,
        CancellationToken cancellationToken)
    {
        using var handle = portal.OpenFeatureService(item);
        var serviceInfo = await handle.FeatureServerClient.GetServiceInfoAsync(handle.ServiceId, cancellationToken);
        var layerId = handle.LayerId ?? serviceInfo.Layers?.FirstOrDefault()?.Id;
        Assert.NotNull(layerId);

        var response = await handle.FeatureServerClient.QueryAsync(
            handle.ServiceId,
            layerId.Value,
            new FeatureServerQueryParams { Where = "1=1" },
            cancellationToken);

        Assert.NotNull(response.Features);
        Assert.NotEmpty(response.Features);
    }

    private static async Task<List<PortalSharingItem>> CollectAllItemsAsync(
        IHonuaPortalClient portal,
        CancellationToken cancellationToken)
    {
        var items = new List<PortalSharingItem>();
        await foreach (var page in portal.SearchPagesAsync(new PortalSearchRequest { Num = 25 }, cancellationToken))
        {
            items.AddRange(page.Results);
        }

        return items;
    }

    private static PortalSharingItem? FindFeatureService(IEnumerable<PortalSharingItem> items, string serviceName)
    {
        var suffix = $"/rest/services/{serviceName}/FeatureServer";
        return items.FirstOrDefault(entry =>
            !string.IsNullOrWhiteSpace(entry.Url) &&
            entry.Url.Contains(suffix, StringComparison.OrdinalIgnoreCase));
    }
}
