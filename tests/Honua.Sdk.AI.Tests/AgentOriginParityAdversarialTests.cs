// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Net;
using System.Net.Sockets;
using Honua.Sdk.AI.Safety;
using Xunit;

namespace Honua.Sdk.AI.Tests;

public sealed class AgentOriginParityAdversarialTests : IDisposable
{
    private readonly TcpListener _listener = new(IPAddress.Loopback, 0);

    public AgentOriginParityAdversarialTests() => _listener.Start();

    private int Port => ((IPEndPoint)_listener.LocalEndpoint).Port;

    [Fact]
    public async Task ValidateOriginAsync_TrailingDotOnAllowedPrivateHost_MatchesAllowedOrigin()
    {
        var policy = new HonuaAgentSafetyPolicy
        {
            AllowedOrigins = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { $"https://localhost:{Port}" },
            HostAddressResolver = (_, _) => ValueTask.FromResult<IReadOnlyList<IPAddress>>([IPAddress.Loopback]),
        };

        var origin = await policy.ValidateOriginAsync(new Uri($"https://localhost.:{Port}/api"));

        Assert.Equal($"https://localhost:{Port}", origin);
    }

    [Fact]
    public async Task CreateHttpHandler_SchemeMismatchOnAllowedPrivateHost_BlocksConnection()
    {
        var policy = new HonuaAgentSafetyPolicy
        {
            AllowedOrigins = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { $"https://localhost:{Port}" },
            HostAddressResolver = (_, _) => ValueTask.FromResult<IReadOnlyList<IPAddress>>([IPAddress.Loopback]),
        };
        using var client = new HttpClient(policy.CreateHttpHandler()) { Timeout = TimeSpan.FromSeconds(5) };

        var failure = await Assert.ThrowsAsync<HttpRequestException>(() => client.GetAsync($"http://localhost:{Port}/api"));

        var violation = Assert.IsType<HonuaAgentSafetyViolation>(failure.InnerException);
        Assert.Equal(HonuaSafetyViolationCode.SsrfBlocked, violation.ViolationCode);
        Assert.False(_listener.Pending());
    }

    public void Dispose() => _listener.Dispose();
}
