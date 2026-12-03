// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Net;
using System.Text;
using Honua.Sdk.Abstractions;
using Honua.Sdk.Offline.Abstractions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Primitives;

namespace Honua.Sdk.Offline.Tests;

public sealed class ReplicaSyncDiRegistrationTests
{
    [Fact]
    public async Task AddHonuaReplicaSync_InjectsAuthHeaderAndResolvesInterfaces()
    {
        string? capturedApiKey = null;
        var services = new ServiceCollection();
        services.AddHonuaReplicaSync(new Uri("https://honua.example.test/"), o =>
        {
            o.ApiKey = "replica-secret";
            o.EnableRetry = false;
            o.PrimaryHttpMessageHandlerFactory = () => new StubHandler(req =>
            {
                capturedApiKey = req.Headers.TryGetValues("X-API-Key", out var values) ? values.FirstOrDefault() : null;
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent("""{"replicaID":"r-1","serverGen":42}""", Encoding.UTF8, "application/json"),
                };
            });
        });

        await using var provider = services.BuildServiceProvider();
        var client = provider.GetRequiredService<IReplicaSyncClient>();
        Assert.NotNull(provider.GetRequiredService<IReplicaUpdateClient>());

        var result = await client.CreateReplicaAsync("parcels", "tablet-1");
        Assert.Equal("r-1", result.ReplicaId);
        Assert.Equal(42, result.ServerGen);
        Assert.Equal("replica-secret", capturedApiKey);
    }

    [Fact]
    public void AddHonuaReplicaSync_ValidatesOptions()
    {
        Assert.Throws<HonuaConfigurationException>(() =>
            new ServiceCollection().AddHonuaReplicaSync(o => o.BaseAddress = null));
        Assert.Throws<HonuaConfigurationException>(() =>
            new ServiceCollection().AddHonuaReplicaSync(new Uri("https://honua.example.test/"), o => o.MaxResponseBytes = 0));
    }

    [Fact]
    public void AddHonuaReplicaSync_ConfigurationSection_BindsMaxResponseBytes()
    {
        var services = new ServiceCollection();
        services.AddHonuaReplicaSync(new StubConfigurationSection(new Dictionary<string, string?>
        {
            ["BaseAddress"] = "https://honua.example.test/",
            ["ApiKey"] = "cfg-key",
            ["EnableRetry"] = "false",
            ["MaxResponseBytes"] = "2097152",
        }));

        using var provider = services.BuildServiceProvider();
        var options = provider.GetRequiredService<IOptions<HonuaReplicaSyncClientOptions>>().Value;
        Assert.Equal("cfg-key", options.ApiKey);
        Assert.Equal(2_097_152L, options.MaxResponseBytes);
    }

    private sealed class StubConfigurationSection(IReadOnlyDictionary<string, string?> values, string key = "Honua")
        : IConfigurationSection
    {
        public string? this[string k]
        {
            get => values.TryGetValue(k, out var value) ? value : null;
            set => throw new NotSupportedException();
        }

        public string Key { get; } = key;
        public string Path { get; } = key;
        public string? Value { get; set; }

        public IEnumerable<IConfigurationSection> GetChildren() => [];

        public IChangeToken GetReloadToken() => new CancellationChangeToken(CancellationToken.None);

        public IConfigurationSection GetSection(string k)
            => new StubConfigurationSection(new Dictionary<string, string?>(), $"{Path}:{k}") { Value = this[k] };
    }

    private sealed class StubHandler(Func<HttpRequestMessage, HttpResponseMessage> responder) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => Task.FromResult(responder(request));
    }
}
