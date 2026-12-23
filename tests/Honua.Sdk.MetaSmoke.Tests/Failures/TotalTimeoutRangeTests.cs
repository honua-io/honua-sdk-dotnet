// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Net;
using Honua.Sdk.Admin;
using Honua.Sdk.Grpc;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Honua.Sdk.MetaSmoke.Tests.Failures;

public sealed class TotalTimeoutRangeTests
{
    [Fact]
    public void LimitLongerThanATimerAccepts_IsRefusedWhenItIsSet()
    {
        var tooLong = TimeSpan.FromDays(50);

        Assert.Throws<ArgumentOutOfRangeException>(() => new HonuaAdminClientOptions { TotalTimeout = tooLong });
        Assert.Throws<ArgumentOutOfRangeException>(() => new HonuaGrpcClientOptions { TotalTimeout = tooLong });
        Assert.Throws<ArgumentOutOfRangeException>(() => new ServiceCollection().AddHonua(options =>
        {
            options.BaseAddress = RestClientHost.BaseAddress;
            options.TotalTimeout = tooLong;
        }));
    }

    [Fact]
    public async Task LongestLimit_LetsARequestThrough()
    {
        using var host = new RestClientHost(
            (_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("{\"data\":{},\"success\":true}") }),
            new() { TotalTimeout = TimeSpan.FromDays(49) });

        await host.Client<HonuaAdminClient>().GetVersionAsync();
    }
}
