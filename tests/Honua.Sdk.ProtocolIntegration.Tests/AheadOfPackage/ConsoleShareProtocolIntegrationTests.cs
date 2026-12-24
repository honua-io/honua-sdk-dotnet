using System.Net.Http.Json;
using System.Text.Json;
using Honua.Sdk.Abstractions;
using Honua.Sdk.Abstractions.Console.Share;
using Honua.Sdk.ConsoleShare;
using Honua.Sdk.ConsoleShare.Extensions;
using Microsoft.Extensions.DependencyInjection;

namespace Honua.Sdk.ProtocolIntegration.Tests;

// Kept under AheadOfPackage because the published packages still call the routes that the server never had.
[Collection(ProtocolIntegrationCollection.Name)]
[Trait("Category", "ProtocolIntegration")]
public sealed class ConsoleShareProtocolIntegrationTests(ProtocolIntegrationFixture fixture)
{
    [ProtocolIntegrationFact]
    public async Task ShareOfAnItem_IsReadChangedLinkedAndEmbedded()
    {
        using var timeout = fixture.CreateTimeoutScope();
        await using var services = BuildServices();
        var share = services.GetRequiredService<IHonuaConsoleShareClient>();
        var itemId = await CreateItemAsync(timeout.Token);

        Assert.Equal(HonuaConsoleShareAccessTier.Private, (await share.GetShareAsync(itemId, timeout.Token)).AccessTier);

        var closure = await share.GetDependencyClosureAsync(itemId, HonuaConsoleShareAccessTier.PublicIndexed, timeout.Token);
        Assert.Equal((itemId, HonuaConsoleShareAccessTier.PublicIndexed), (closure.ItemId, closure.TargetTier));

        var opened = await share.UpdateAccessAsync(
            itemId,
            new HonuaShareAccessUpdate { AccessTier = HonuaConsoleShareAccessTier.PublicIndexed, AllowDependencyConflicts = true },
            timeout.Token);
        Assert.Equal(HonuaConsoleShareAccessTier.PublicIndexed, opened.AccessTier);

        await CreateAndRevokeLinkAsync(share, itemId, timeout.Token);

        var embed = await share.UpdateEmbedAsync(
            itemId,
            new HonuaEmbedUpdate { Enabled = true, Audience = HonuaEmbedAudience.Content, AllowDependencyConflicts = true },
            timeout.Token);
        Assert.True(embed.EmbedEnabled);
        var token = await share.CreateEmbedTokenAsync(
            itemId, new HonuaEmbedTokenRequest { Audience = HonuaEmbedAudience.Content }, timeout.Token);
        Assert.False(string.IsNullOrEmpty(token.Token));
    }

    [ProtocolIntegrationFact]
    public async Task MissingItem_IsNotFound()
    {
        using var timeout = fixture.CreateTimeoutScope();
        await using var services = BuildServices();

        var exception = await Assert.ThrowsAnyAsync<HonuaHttpException>(
            () => services.GetRequiredService<IHonuaConsoleShareClient>().GetShareAsync("no-such-item", timeout.Token));

        Assert.Equal(HonuaFailureKind.NotFound, exception.FailureKind);
    }

    [ProtocolIntegrationFact]
    public async Task OpenDataPageOfAnItem_IsWrittenAndRead()
    {
        using var timeout = fixture.CreateTimeoutScope();
        await using var services = BuildServices();
        var openData = services.GetRequiredService<IHonuaConsoleShareOpenDataClient>();
        var itemId = await CreateItemAsync(timeout.Token);

        await openData.UpdatePageAsync(itemId, new HonuaUpdateOpenDataPageRequest { Title = "Parks", License = "CC-BY-4.0" }, timeout.Token);

        Assert.Equal("Parks", (await openData.GetPageAsync(itemId, timeout.Token)).Page.Title);
        Assert.NotNull(await openData.GetEligibilityAsync(itemId, timeout.Token));
    }

    [ProtocolIntegrationFact]
    public async Task ExportDefinitions_AreReadable()
    {
        using var timeout = fixture.CreateTimeoutScope();
        await using var services = BuildServices();
        var exports = services.GetRequiredService<IHonuaConsoleShareExportClient>();

        Assert.NotNull(await exports.ListExportDefinitionsAsync(cancellationToken: timeout.Token));
    }

    private static async Task CreateAndRevokeLinkAsync(IHonuaConsoleShareClient share, string itemId, CancellationToken cancellationToken)
    {
        var link = await share.CreatePublicLinkAsync(itemId, cancellationToken: cancellationToken);
        Assert.False(string.IsNullOrEmpty(link.Token));
        Assert.False(await IsExpiredAsync());

        await share.RevokePublicLinkAsync(itemId, link.TokenId, cancellationToken);
        Assert.True(await IsExpiredAsync());

        async Task<bool> IsExpiredAsync() =>
            Assert.Single(await share.ListPublicLinksAsync(itemId, cancellationToken), listed => listed.TokenId == link.TokenId).IsExpired;
    }

    private ServiceProvider BuildServices() => new ServiceCollection()
        .AddHonuaConsoleShare(Configure)
        .AddHonuaConsoleShareExport(Configure)
        .AddHonuaConsoleShareOpenData(Configure)
        .BuildServiceProvider();

    private void Configure(HonuaConsoleShareClientOptions options)
    {
        options.BaseAddress = fixture.BaseUri;
        options.ApiKey = fixture.Options.ApiKey;
    }

    private async Task<string> CreateItemAsync(CancellationToken cancellationToken)
    {
        using var http = new HttpClient { BaseAddress = fixture.BaseUri };
        http.DefaultRequestHeaders.Add("X-API-Key", fixture.Options.ApiKey);
        using var response = await http.PostAsJsonAsync(
            "/api/v1/console/content", new { name = $"sdk-live-{Guid.NewGuid():N}", itemType = "dataset" }, cancellationToken);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>(cancellationToken);
        Assert.True(response.IsSuccessStatusCode, body.ToString());
        return body.GetProperty("data").GetProperty("id").GetString()!;
    }
}
