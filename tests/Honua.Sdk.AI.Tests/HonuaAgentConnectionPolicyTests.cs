// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Net;
using System.Net.Sockets;
using Honua.Sdk.AI.Safety;
using Xunit;

namespace Honua.Sdk.AI.Tests;

public sealed class HonuaAgentConnectionPolicyTests : IDisposable
{
    private static readonly IPAddress PublicAddress = IPAddress.Parse("93.184.216.34");

    private readonly TcpListener _listener = new(IPAddress.Loopback, 0);

    public HonuaAgentConnectionPolicyTests() => _listener.Start();

    private int Port => ((IPEndPoint)_listener.LocalEndpoint).Port;

    [Fact]
    public async Task HandlerRefusesAHostWhoseAddressBecomesPrivateAfterValidation()
    {
        var addresses = new Queue<IPAddress>([PublicAddress, IPAddress.Loopback]);
        var origin = new Uri($"http://gis.example.com:{Port}");
        var policy = new HonuaAgentSafetyPolicy
        {
            AllowedOrigins = new HashSet<string> { origin.OriginalString },
            HostAddressResolver = (_, _) => ValueTask.FromResult<IReadOnlyList<IPAddress>>([addresses.Dequeue()]),
        };
        using var client = CreateClient(policy);

        await policy.ValidateOriginAsync(origin);
        var failure = await Assert.ThrowsAsync<HttpRequestException>(() => client.GetAsync(origin));

        var violation = Assert.IsType<HonuaAgentSafetyViolation>(failure.InnerException);
        Assert.Equal(HonuaSafetyViolationCode.SsrfBlocked, violation.ViolationCode);
        Assert.False(_listener.Pending());
    }

    [Fact]
    public async Task HandlerRefusesAPrivateAddressLiteral()
    {
        using var client = CreateClient(new HonuaAgentSafetyPolicy());

        var failure = await Assert.ThrowsAsync<HttpRequestException>(() => client.GetAsync($"http://127.0.0.1:{Port}"));

        Assert.IsType<HonuaAgentSafetyViolation>(failure.InnerException);
        Assert.False(_listener.Pending());
    }

    [Fact]
    public async Task HandlerConnectsWhenPrivateNetworksAreAllowed()
        => await AssertConnectsAsync(new HonuaAgentSafetyPolicy { AllowPrivateNetworks = true });

    [Fact]
    public async Task HandlerConnectsToAnExplicitlyAllowedPrivateHost()
    {
        var policy = new HonuaAgentSafetyPolicy
        {
            AllowedOrigins = new HashSet<string> { $"http://localhost:{Port}" },
        };

        await policy.ValidateOriginAsync(new Uri($"http://localhost:{Port}"));
        await AssertConnectsAsync(policy);
    }

    [Fact]
    public async Task HandlerRefusesAnotherPortOfAnExplicitlyAllowedPrivateHost()
    {
        var policy = new HonuaAgentSafetyPolicy { AllowedOrigins = new HashSet<string> { "http://localhost:1" } };
        using var client = CreateClient(policy);

        var failure = await Assert.ThrowsAsync<HttpRequestException>(() => client.GetAsync($"http://localhost:{Port}"));

        Assert.IsType<HonuaAgentSafetyViolation>(failure.InnerException);
    }

    [Fact]
    public async Task ValidationResolvesHostNamesWithTheSystemResolverByDefault()
    {
        var hostName = Dns.GetHostName();
        var isPrivate = (await Dns.GetHostAddressesAsync(hostName)).Any(IsPrivateOrLoopback);
        Assert.True(isPrivate, "This machine's own name is expected to resolve to a private address.");

        var violation = await Assert.ThrowsAsync<HonuaAgentSafetyViolation>(
            async () => await new HonuaAgentSafetyPolicy().ValidateOriginAsync(new Uri($"https://{hostName}")));

        Assert.Equal(HonuaSafetyViolationCode.SsrfBlocked, violation.ViolationCode);
    }

    public void Dispose() => _listener.Dispose();

    private static HttpClient CreateClient(HonuaAgentSafetyPolicy policy)
        => new(policy.CreateHttpHandler()) { Timeout = TimeSpan.FromSeconds(10) };

    private async Task AssertConnectsAsync(HonuaAgentSafetyPolicy policy)
    {
        using var client = CreateClient(policy);
        var request = client.GetStringAsync($"http://localhost:{Port}");
        using var connection = await _listener.AcceptTcpClientAsync();
        await using var stream = connection.GetStream();
        await stream.WriteAsync("HTTP/1.1 200 OK\r\nContent-Length: 2\r\nConnection: close\r\n\r\nok"u8.ToArray());

        Assert.Equal("ok", await request);
    }

    private static bool IsPrivateOrLoopback(IPAddress address)
        => IPAddress.IsLoopback(address)
            || address.IsIPv6LinkLocal
            || (address.AddressFamily == AddressFamily.InterNetwork
                && address.GetAddressBytes() is ([10, ..] or [172, >= 16 and <= 31, ..] or [192, 168, ..]));
}
