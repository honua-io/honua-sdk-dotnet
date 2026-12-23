// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Reflection;
using Honua.Sdk.Abstractions.Features;
using Honua.Sdk.OgcFeatures.Wfs.Extensions;
using Microsoft.Extensions.DependencyInjection;

namespace Honua.Sdk.OgcFeatures.WfsTests;

public sealed class ClientOptionsTests
{
    [Fact]
    public void DefaultTimeout_IsOneHundredSeconds()
    {
        var options = new HonuaWfsClientOptions();

        Assert.Equal(TimeSpan.FromSeconds(100), options.Timeout);
    }

    [Fact]
    public void AddHonuaWfs_LeavesTheTimeoutToTheRequestPipeline()
    {
        var timeout = TimeSpan.FromSeconds(43);
        var services = new ServiceCollection();
        services.AddHonuaWfs(options =>
        {
            options.BaseAddress = new Uri("https://localhost:5001");
            options.EnableRetry = false;
            options.Timeout = timeout;
        });

        using var provider = services.BuildServiceProvider();
        var client = provider.GetRequiredService<HonuaWfsClient>();

        Assert.Equal(Timeout.InfiniteTimeSpan, GetHttpClient(client).Timeout);
    }

    [Fact]
    public void AddHonuaWfs_RegistersWfsTransactionAndSharedEditClient()
    {
        var services = new ServiceCollection();
        services.AddHonuaWfs(options =>
        {
            options.BaseAddress = new Uri("https://localhost:5001");
            options.EnableRetry = false;
        });

        using var provider = services.BuildServiceProvider();
        var txClient = provider.GetRequiredService<IHonuaWfsTransactionClient>();
        var editClient = Assert.Single(provider.GetServices<IHonuaFeatureEditClient>());
        var attachmentClient = Assert.Single(provider.GetServices<IHonuaFeatureAttachmentClient>());

        Assert.NotNull(txClient);
        Assert.Equal("wfs", editClient.ProviderName);
        Assert.True(editClient.EditCapabilities.SupportsAdds);
        Assert.True(editClient.EditCapabilities.SupportsUpdates);
        Assert.False(editClient.EditCapabilities.SupportsPatches);
        Assert.True(editClient.EditCapabilities.SupportsDeletes);
        Assert.True(editClient.EditCapabilities.SupportsRollbackOnFailure);
        Assert.Null(editClient.EditCapabilities.UnsupportedReason);
        Assert.Equal("wfs", attachmentClient.ProviderName);
        Assert.False(attachmentClient.AttachmentCapabilities.SupportsList);
        Assert.Contains("attachment operations", attachmentClient.AttachmentCapabilities.UnsupportedReason);
    }

    [Fact]
    public void AddHonuaWfs_InvalidTimeout_Throws()
    {
        var services = new ServiceCollection();

        var ex = Assert.Throws<Honua.Sdk.Abstractions.HonuaConfigurationException>(() =>
            services.AddHonuaWfs(options => { options.BaseAddress = new Uri("https://localhost:5001"); options.Timeout = TimeSpan.FromMilliseconds(10); }));

        Assert.Contains("timeout", ex.Message, StringComparison.OrdinalIgnoreCase);
    }

    private static HttpClient GetHttpClient(HonuaWfsClient client)
    {
        var field = typeof(HonuaWfsClient).GetField("_httpClient", BindingFlags.Instance | BindingFlags.NonPublic);
        Assert.NotNull(field);

        var value = field!.GetValue(client);
        return Assert.IsType<HttpClient>(value);
    }
}
