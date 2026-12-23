// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Net;
using System.Net.Sockets;

namespace Honua.Sdk.Grpc.Tests.Transport;

public sealed class InProcessGrpcServerFixtureTests
{
    [Fact]
    public async Task PortTakenBeforeTheServerStarts_DoesNotStopIt()
    {
        var fixture = new InProcessGrpcServerFixture();
        using var otherProgram = new TcpListener(IPAddress.Loopback, PortBeforeTheStart(fixture));
        otherProgram.Start();
        try
        {
            await fixture.InitializeAsync();

            Uri[] addresses = [fixture.GrpcWebOnlyAddress, fixture.NativeAddress, fixture.CleartextGrpcWebOnlyAddress];
            Assert.Equal(addresses.Length, addresses.Select(address => address.Port).Distinct().Count());
        }
        finally
        {
            await fixture.DisposeAsync();
        }
    }

    private static int PortBeforeTheStart(InProcessGrpcServerFixture fixture)
        => Record.Exception(() => fixture.NativeAddress) is null ? fixture.NativeAddress.Port : 0;
}
