// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Net;
using Honua.Sdk.GeoServices.Extensions;
using Honua.Sdk.GeoServices.FeatureServer.Models;
using Honua.Sdk.GeoServices.Portal;
using Honua.Sdk.GeoServices.Portal.Exceptions;
using Honua.Sdk.GeoServices.Portal.Models;
using Microsoft.Extensions.DependencyInjection;

namespace Honua.Sdk.ProtocolIntegration.Tests;

// Kept under AheadOfPackage because the installed-package certification consumer compiles only
// top-level files in this project against the published NuGet package, which predates the Portal client.
[Collection(ProtocolIntegrationCollection.Name)]
[Trait("Category", "ProtocolIntegration")]
public sealed class PortalProtocolIntegrationTests(ProtocolIntegrationFixture fixture)
{
    private const long MinUnixMilliseconds = 1_000_000_000_000L;

    [ProtocolIntegrationFact(requiredFixture: ProtocolIntegrationRequiredFixture.Portal)]
    public async Task PortalFacade_DiscoversSeededTiersAndQueriesFeatureServerEndToEnd()
    {
        using var timeout = fixture.CreateTimeoutScope();
        await using var services = new ServiceCollection()
            .AddHonuaPortal(options => options.BaseAddress = fixture.Options.PortalBaseUri ?? fixture.BaseUri)
            .BuildServiceProvider();
        var portal = services.GetRequiredService<IHonuaPortalClient>();

        var info = await TryGetInfoAsync(portal, timeout.Token);
        if (info is null)
        {
            return;
        }

        Assert.NotNull(info.AuthInfo);
        Assert.False(string.IsNullOrWhiteSpace(info.AuthInfo.TokenServicesUrl));

        await VerifyAnonymousTierAsync(portal, timeout.Token);
        await VerifyConfiguredAuthenticatedTiersAsync(portal, timeout.Token);
    }

    private async Task<PortalInfo?> TryGetInfoAsync(IHonuaPortalClient portal, CancellationToken cancellationToken)
    {
        try
        {
            return await portal.GetInfoAsync(cancellationToken);
        }
        catch (HonuaPortalException ex) when (ex.StatusCode == HttpStatusCode.NotFound && !fixture.Options.PortalRequired)
        {
            return null;
        }
    }

    private static async Task VerifyAnonymousTierAsync(IHonuaPortalClient portal, CancellationToken cancellationToken)
    {
        var anonymousSelf = await portal.GetPortalSelfAsync(cancellationToken: cancellationToken);
        Assert.True(anonymousSelf.IsPortal);
        Assert.Null(anonymousSelf.User);

        var anonymousItems = await CollectAllItemsAsync(portal, cancellationToken);
        var publicItem = FindFeatureService(anonymousItems, "portal_public");
        Assert.NotNull(publicItem);
        Assert.Equal("public", publicItem.Access);
        Assert.Null(FindFeatureService(anonymousItems, "portal_org"));
        Assert.Null(FindFeatureService(anonymousItems, "portal_private"));

        var fetchedPublic = await portal.GetItemAsync(publicItem.Id, cancellationToken: cancellationToken);
        await VerifyFeatureServiceQueryAsync(portal, fetchedPublic, cancellationToken);
    }

    private async Task VerifyConfiguredAuthenticatedTiersAsync(IHonuaPortalClient portal, CancellationToken cancellationToken)
    {
        if (!string.IsNullOrWhiteSpace(fixture.Options.PortalUsername) &&
            !string.IsNullOrWhiteSpace(fixture.Options.PortalPassword))
        {
            await VerifyAuthenticatedTierAsync(
                portal,
                (fixture.Options.PortalUsername, fixture.Options.PortalPassword),
                ("portal_org", "org"),
                cancellationToken);
        }

        if (!string.IsNullOrWhiteSpace(fixture.Options.PortalAdminUsername) &&
            !string.IsNullOrWhiteSpace(fixture.Options.PortalAdminPassword))
        {
            await VerifyAuthenticatedTierAsync(
                portal,
                (fixture.Options.PortalAdminUsername, fixture.Options.PortalAdminPassword),
                ("portal_private", "private"),
                cancellationToken);
        }
    }

    private static async Task VerifyAuthenticatedTierAsync(
        IHonuaPortalClient portal,
        (string Username, string Password) credentials,
        (string ServiceName, string ExpectedAccess) tier,
        CancellationToken cancellationToken)
    {
        var credential = await portal.GenerateTokenAsync(
            new PortalGenerateTokenRequest { Username = credentials.Username, Password = credentials.Password },
            cancellationToken);

        Assert.False(string.IsNullOrWhiteSpace(credential.Token));
        Assert.True(credential.Expires >= MinUnixMilliseconds, "Expected Unix-millisecond token expiration.");

        var self = await portal.GetPortalSelfAsync(cancellationToken: cancellationToken);
        Assert.NotNull(self.User);

        var items = await CollectAllItemsAsync(portal, cancellationToken);
        var discovered = FindFeatureService(items, tier.ServiceName);
        Assert.NotNull(discovered);
        Assert.Equal(tier.ExpectedAccess, discovered.Access);

        await VerifyFeatureServiceQueryAsync(portal, discovered, cancellationToken);
    }

    private static async Task VerifyFeatureServiceQueryAsync(
        IHonuaPortalClient portal,
        PortalSharingItem item,
        CancellationToken cancellationToken)
    {
        using var handle = portal.OpenFeatureService(item);
        var serviceInfo = await handle.FeatureServerClient.GetServiceInfoAsync(handle.ServiceId, cancellationToken);
        var resolvedLayerId = handle.LayerId
            ?? serviceInfo.Layers?.FirstOrDefault()?.Id
            ?? throw new InvalidOperationException("FeatureServer metadata did not advertise a queryable layer.");

        var response = await handle.FeatureServerClient.QueryAsync(
            handle.ServiceId,
            resolvedLayerId,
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
