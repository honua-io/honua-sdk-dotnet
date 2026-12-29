// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Grpc.Core;
using Honua.Sdk.Abstractions.Features;
using Honua.Sdk.Grpc.Conversion;
using Moq;
using Proto = Geospatial.V1;

namespace Honua.Sdk.Grpc.Tests;

public sealed class StoredAttributeValueTests
{
    public static TheoryData<Proto.AttributeValue, string> UnusualValues => new()
    {
        { new Proto.AttributeValue { DoubleValue = double.NaN }, "\"NaN\"" },
        { new Proto.AttributeValue { DoubleValue = double.NegativeInfinity }, "\"-Infinity\"" },
        { new Proto.AttributeValue { FloatValue = float.PositiveInfinity }, "\"Infinity\"" },
        { new Proto.AttributeValue { DecimalValue = "NaN" }, "\"NaN\"" },
        { new Proto.AttributeValue { DecimalValue = "1E+5" }, "100000" },
        { new Proto.AttributeValue { DecimalValue = "123456789012345678901234567890" }, "\"123456789012345678901234567890\"" },
        { new Proto.AttributeValue { DecimalValue = "1.2345678901234567890123456789012345" }, "\"1.2345678901234567890123456789012345\"" },
        { new Proto.AttributeValue { DateValue = "infinity" }, "\"infinity\"" },
        { new Proto.AttributeValue { TimeValue = "24:00:00" }, "\"24:00:00\"" },
        { new Proto.AttributeValue { TimestampOffsetValue = "-infinity" }, "\"-infinity\"" },
        { new Proto.AttributeValue { DatetimeValue = long.MaxValue }, "9223372036854775807" },
    };

    [Theory]
    [MemberData(nameof(UnusualValues))]
    public async Task RowWithAnUnusualValue_IsReadWithTheOtherRows(Proto.AttributeValue value, string expected)
    {
        var response = new Proto.QueryFeaturesResponse();
        response.Features.Add(Row(1, new Proto.AttributeValue { DoubleValue = 1.5 }));
        response.Features.Add(Row(2, value));
        var stub = new Mock<Proto.FeatureService.FeatureServiceClient>();
        stub.Setup(c => c.QueryFeaturesAsync(
                It.IsAny<Proto.QueryFeaturesRequest>(), It.IsAny<Metadata>(), It.IsAny<DateTime?>(), It.IsAny<CancellationToken>()))
            .Returns(new AsyncUnaryCall<Proto.QueryFeaturesResponse>(
                Task.FromResult(response), Task.FromResult(new Metadata()), () => Status.DefaultSuccess, () => [], () => { }));

        var result = await new HonuaGrpcClient(stub.Object).QueryAsync(new FeatureQueryRequest
        {
            Source = new FeatureSource { ServiceId = "svc", LayerId = 0 },
        });

        Assert.Equal(["1.5", expected], result.Features.Select(feature => feature.Attributes["value"].GetRawText()));
    }

    [Fact]
    public void TimestampWithAnOffset_IsWrittenBackUnchanged()
    {
        var stored = new Proto.AttributeValue { TimestampOffsetValue = "2026-11-20T14:35:22.1234567-10:00" };

        Assert.Equal(stored, ProtoAdapter.ConvertAttributeToProto(ProtoAdapter.ConvertAttribute(stored)));
    }

    private static Proto.Feature Row(long id, Proto.AttributeValue value)
    {
        var feature = new Proto.Feature { Id = id };
        feature.Attributes["value"] = value;
        return feature;
    }
}
