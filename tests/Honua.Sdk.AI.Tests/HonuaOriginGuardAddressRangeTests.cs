// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Net;
using System.Net.Sockets;
using Honua.Sdk.AI.Safety;
using Xunit;

namespace Honua.Sdk.AI.Tests;

public sealed class HonuaOriginGuardAddressRangeTests
{
    [Theory]
    [InlineData("0.0.0.0/8")]
    [InlineData("10.0.0.0/8")]
    [InlineData("100.64.0.0/10")]
    [InlineData("127.0.0.0/8")]
    [InlineData("169.254.0.0/16")]
    [InlineData("172.16.0.0/12")]
    [InlineData("192.0.0.0/24")]
    [InlineData("192.0.2.0/24")]
    [InlineData("192.88.99.0/24")]
    [InlineData("192.168.0.0/16")]
    [InlineData("198.18.0.0/15")]
    [InlineData("198.51.100.0/24")]
    [InlineData("203.0.113.0/24")]
    [InlineData("224.0.0.0/4")]
    [InlineData("240.0.0.0/4")]
    [InlineData("::/128")]
    [InlineData("::1/128")]
    [InlineData("::ffff:0:0/96")]
    [InlineData("::/96")]
    [InlineData("::ffff:0:0:0/96")]
    [InlineData("64:ff9b::/96")]
    [InlineData("64:ff9b:1::/48")]
    [InlineData("100::/64")]
    [InlineData("100:0:0:1::/64")]
    [InlineData("2001::/23")]
    [InlineData("2001:db8::/32")]
    [InlineData("2002::/16")]
    [InlineData("3fff::/20")]
    [InlineData("5f00::/16")]
    [InlineData("fc00::/7")]
    [InlineData("fe80::/10")]
    [InlineData("fec0::/10")]
    [InlineData("ff00::/8")]
    public void ValidateOrigin_ReservedRange_BlocksItsFirstAndLastAddress(string range)
    {
        var network = IPNetwork.Parse(range);

        AssertBlocked(network.BaseAddress);
        AssertBlocked(LastAddress(network));
    }

    [Theory]
    [InlineData("1.0.0.0")]
    [InlineData("9.255.255.255")]
    [InlineData("11.0.0.0")]
    [InlineData("100.63.255.255")]
    [InlineData("100.128.0.0")]
    [InlineData("126.255.255.255")]
    [InlineData("128.0.0.0")]
    [InlineData("169.253.255.255")]
    [InlineData("169.255.0.0")]
    [InlineData("172.15.255.255")]
    [InlineData("172.32.0.0")]
    [InlineData("191.255.255.255")]
    [InlineData("192.0.1.0")]
    [InlineData("192.0.3.0")]
    [InlineData("192.88.98.255")]
    [InlineData("192.88.100.0")]
    [InlineData("192.167.255.255")]
    [InlineData("192.169.0.0")]
    [InlineData("198.17.255.255")]
    [InlineData("198.20.0.0")]
    [InlineData("198.51.99.255")]
    [InlineData("198.51.101.0")]
    [InlineData("203.0.112.255")]
    [InlineData("203.0.114.0")]
    [InlineData("223.255.255.255")]
    [InlineData("2001:200::")]
    [InlineData("2001:db7:ffff:ffff:ffff:ffff:ffff:ffff")]
    [InlineData("2001:db9::")]
    [InlineData("2003::")]
    [InlineData("3ffe:ffff:ffff:ffff:ffff:ffff:ffff:ffff")]
    [InlineData("3fff:1000::")]
    public void ValidateOrigin_PublicAddressBesideAReservedRange_IsAllowed(string address)
    {
        var origin = new HonuaAgentSafetyPolicy().ValidateOrigin(OriginOf(IPAddress.Parse(address)), "honua_query_features");

        Assert.StartsWith("https://", origin, StringComparison.Ordinal);
    }

    private static void AssertBlocked(IPAddress address)
    {
        var violation = Assert.Throws<HonuaAgentSafetyViolation>(
            () => new HonuaAgentSafetyPolicy().ValidateOrigin(OriginOf(address), "honua_query_features"));

        Assert.Equal(HonuaSafetyViolationCode.SsrfBlocked, violation.ViolationCode);
    }

    private static Uri OriginOf(IPAddress address)
        => new(address.AddressFamily == AddressFamily.InterNetworkV6 ? $"https://[{address}]" : $"https://{address}");

    private static IPAddress LastAddress(IPNetwork network)
    {
        var bytes = network.BaseAddress.GetAddressBytes();
        for (var bit = network.PrefixLength; bit < bytes.Length * 8; bit++)
        {
            bytes[bit / 8] |= (byte)(0x80 >> (bit % 8));
        }

        return new IPAddress(bytes);
    }
}
