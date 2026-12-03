// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.AI.Mcp;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Primitives;
using Xunit;

namespace Honua.Sdk.AI.Tests;

public sealed class HonuaMcpDiOverloadsTests
{
    [Fact]
    public void AddHonuaMcpClient_RootUriAndConfigurationOverloads_RegisterClient()
    {
        var baseUri = new Uri("https://honua.example.com");

        var uriServices = new ServiceCollection();
        uriServices.AddHonuaMcpClient(baseUri, o => { o.ApiKey = "uri-key"; o.EnableRetry = false; });

        using (var provider = uriServices.BuildServiceProvider())
        {
            Assert.NotNull(provider.GetRequiredService<IHonuaMcpClient>());
            Assert.Equal("uri-key", provider.GetRequiredService<IOptions<HonuaMcpClientOptions>>().Value.ApiKey);
        }

        var cfgServices = new ServiceCollection();
        cfgServices.AddHonuaMcpClient(new StubConfigurationSection(new Dictionary<string, string?>
        {
            ["BaseAddress"] = baseUri.AbsoluteUri,
            ["ApiKey"] = "cfg-key",
            ["EnableRetry"] = "false",
            ["EndpointPath"] = "/custom/mcp",
            ["ProtocolVersion"] = "2026-01-01",
            ["MaxResponseBytes"] = "4194304",
        }));

        using var cfgProvider = cfgServices.BuildServiceProvider();
        Assert.NotNull(cfgProvider.GetRequiredService<IHonuaMcpClient>());
        var bound = cfgProvider.GetRequiredService<IOptions<HonuaMcpClientOptions>>().Value;
        Assert.Equal("cfg-key", bound.ApiKey);
        Assert.Equal("/custom/mcp", bound.EndpointPath);
        Assert.Equal("2026-01-01", bound.ProtocolVersion);
        Assert.Equal(4_194_304L, bound.MaxResponseBytes);
    }

    private sealed class StubConfigurationSection(IReadOnlyDictionary<string, string?> values, string key = "Honua")
        : IConfigurationSection
    {
        public string? this[string childKey]
        {
            get => values.TryGetValue(childKey, out var value) ? value : null;
            set => throw new NotSupportedException();
        }

        public string Key { get; } = key;

        public string Path { get; } = key;

        public string? Value
        {
            get => null;
            set => throw new NotSupportedException();
        }

        public IEnumerable<IConfigurationSection> GetChildren() => [];

        public IChangeToken GetReloadToken() => NullChangeToken.Instance;

        public IConfigurationSection GetSection(string childKey)
            => new StubConfigurationSection(new Dictionary<string, string?>(), $"{Path}:{childKey}");
    }

    private sealed class NullChangeToken : IChangeToken
    {
        public static readonly NullChangeToken Instance = new();

        public bool HasChanged => false;

        public bool ActiveChangeCallbacks => false;

        public IDisposable RegisterChangeCallback(Action<object?> callback, object? state) => EmptyDisposable.Instance;

        private sealed class EmptyDisposable : IDisposable
        {
            public static readonly EmptyDisposable Instance = new();

            public void Dispose()
            {
            }
        }
    }
}
