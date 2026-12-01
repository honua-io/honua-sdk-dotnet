// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

using Xunit;

namespace Honua.Sdk.Cog.Tests;

public sealed class HonuaCogDiAndDisposeTests
{
    [Fact]
    public void AddHonuaCog_RootNamespaceOverloadsAndPostConfigure_Work()
    {
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Cog:BaseAddress"] = "https://cog.example.com",
                ["Cog:ApiKey"] = "cfg-key",
            })
            .Build();

        var services = new ServiceCollection();
        services.AddHonuaCog(config.GetSection("Cog"));
        services.PostConfigure<HonuaCogClientOptions>(o => o.ApiKey = "post-key");

        using var provider = services.BuildServiceProvider();
        Assert.NotNull(provider.GetRequiredService<IHonuaCogClient>());
        Assert.Equal("post-key", provider.GetRequiredService<IOptions<HonuaCogClientOptions>>().Value.ApiKey);
    }

    [Fact]
    public async Task HonuaCogSession_ImplementsIAsyncDisposable()
    {
        await using var session = HonuaCogSession.Open(new Uri("https://cog.example.com/dem.tif"));
        Assert.IsAssignableFrom<IAsyncDisposable>(session);
    }
}
