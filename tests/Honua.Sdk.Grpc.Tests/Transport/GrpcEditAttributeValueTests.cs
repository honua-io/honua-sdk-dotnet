// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Text.Json;
using Honua.Sdk.Abstractions.Features;
using Honua.Sdk.Grpc.Conversion;
using Microsoft.Extensions.Options;
using Proto = Geospatial.V1;

namespace Honua.Sdk.Grpc.Tests.Transport;

public sealed class GrpcEditAttributeValueTests(InProcessGrpcServerFixture server)
    : IClassFixture<InProcessGrpcServerFixture>
{
    [Theory]
    [InlineData("""{"b": {"Z":1,"z":2}, "a": [1.10, null, ""]}""")]
    [InlineData("""["x", 2.50, {"k":true}]""")]
    public async Task SharedUpdate_JsonValue_ReachesTheServerByteExact(string json)
    {
        var value = await SendAttributeAsync(json);

        Assert.Equal(Proto.AttributeValue.ValueOneofCase.JsonValue, value.ValueCase);
        Assert.Equal(json, value.JsonValue);
    }

    [Theory]
    [InlineData("12345678901234.56789")]
    [InlineData("-0.1234567890123456789")]
    [InlineData("18446744073709551616")]
    public async Task SharedUpdate_NumberADoubleCannotHold_UsesTheDecimalField(string number)
    {
        var value = await SendAttributeAsync(number);

        Assert.Equal(Proto.AttributeValue.ValueOneofCase.DecimalValue, value.ValueCase);
        Assert.Equal(number, value.DecimalValue);
    }

    [Theory]
    [InlineData("0.1", 0.1)]
    [InlineData("-1.50", -1.5)]
    [InlineData("1.7976931348623157E+308", double.MaxValue)]
    [InlineData("2.5e-7", 2.5e-7)]
    [InlineData("0.30000000000000004", 0.30000000000000004)]
    [InlineData("0.000", 0.0)]
    public async Task SharedUpdate_NumberADoubleHolds_UsesTheDoubleField(string number, double expected)
    {
        var value = await SendAttributeAsync(number);

        Assert.Equal(Proto.AttributeValue.ValueOneofCase.DoubleValue, value.ValueCase);
        Assert.Equal(expected, value.DoubleValue);
    }

    [Theory]
    [InlineData("0.1234567890123456789012345678901234567")]
    [InlineData("1e999")]
    [InlineData("1.5e-99999999999999999999")]
    public async Task SharedUpdate_NumberNoFieldCanHold_ThrowsBeforeSending(string number)
    {
        var sentBefore = server.ReceivedEdits.Count;

        await Assert.ThrowsAsync<NotSupportedException>(() => SendAttributeAsync(number));

        Assert.Equal(sentBefore, server.ReceivedEdits.Count);
    }

    [Fact]
    public void ConvertAttributeToProto_UnsupportedType_Throws()
    {
        var error = Assert.Throws<NotSupportedException>(
            () => ProtoAdapter.ConvertAttributeToProto(new Dictionary<string, object?> { ["a"] = 1 }));

        Assert.Contains("Dictionary", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void ConvertAttributeToProto_SmallAndUnsignedIntegers_KeepTheirNumericType()
    {
        Assert.Equal(-8, ProtoAdapter.ConvertAttributeToProto((sbyte)-8).Int32Value);
        Assert.Equal(8, ProtoAdapter.ConvertAttributeToProto((byte)8).Int32Value);
        Assert.Equal(-16, ProtoAdapter.ConvertAttributeToProto((short)-16).Int32Value);
        Assert.Equal(16, ProtoAdapter.ConvertAttributeToProto((ushort)16).Int32Value);
        Assert.Equal(uint.MaxValue, ProtoAdapter.ConvertAttributeToProto(uint.MaxValue).Int64Value);
        Assert.Equal(64, ProtoAdapter.ConvertAttributeToProto(64UL).Int64Value);
        Assert.Equal("18446744073709551615", ProtoAdapter.ConvertAttributeToProto(ulong.MaxValue).DecimalValue);
    }

    [Fact]
    public void ConvertAttributeToProto_Guid_IsSentAsText()
    {
        var id = Guid.Parse("3f2504e0-4f89-11d3-9a0c-0305e82c3301");

        Assert.Equal("3f2504e0-4f89-11d3-9a0c-0305e82c3301", ProtoAdapter.ConvertAttributeToProto(id).StringValue);
    }

    private async Task<Proto.AttributeValue> SendAttributeAsync(string json)
    {
        using var client = new HonuaGrpcClient(Options.Create(new HonuaGrpcClientOptions
        {
            BaseAddress = server.NativeAddress,
            EnableRetry = false,
        }));
        using var document = JsonDocument.Parse(json);

        var response = await client.ApplyEditsAsync(new FeatureEditRequest
        {
            Source = new FeatureSource { ServiceId = "parcels", LayerId = 0 },
            Updates =
            [
                new FeatureEditFeature
                {
                    ObjectId = 7,
                    Attributes = new Dictionary<string, JsonElement> { ["value"] = document.RootElement },
                },
            ],
        });

        Assert.True(response.Succeeded);
        return Assert.Single(server.ReceivedEdits.Last().Updates).Attributes["value"];
    }
}
