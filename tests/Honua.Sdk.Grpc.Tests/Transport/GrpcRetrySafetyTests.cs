// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Reflection;
using Google.Protobuf.Reflection;
using Grpc.Core;
using Grpc.Net.Client;
using Microsoft.Extensions.Options;
using Proto = Geospatial.V1;

namespace Honua.Sdk.Grpc.Tests.Transport;

public sealed class GrpcRetrySafetyTests(InProcessGrpcServerFixture server) : IClassFixture<InProcessGrpcServerFixture>
{
    private const int MaxAttempts = 2;

    private static readonly HashSet<string> ReadMethods =
    [
        "geospatial.v1.FeatureService/QueryFeatures",
        "geospatial.v1.FeatureService/QueryFeaturesStream",
        "geospatial.v1.FeatureService/DownloadReplicaPage",
        "geospatial.v1.FeatureService/DescribeService",
        "geospatial.v1.FeatureService/DescribeLayer",
        "geospatial.v1.FeatureService/QueryRelatedRecords",
        "geospatial.v1.FeatureService/ListAttachments",
        "geospatial.v1.FeatureService/GetAttachmentUrl",
        "geospatial.v1.ProcessService/ValidatePlan",
        "geospatial.v1.ProcessService/DryRunPlan",
        "geospatial.v1.ProcessService/GetJob",
        "geospatial.v1.ProcessService/GetJobResult",
        "geospatial.v1.SceneService/ListScenes",
        "geospatial.v1.SceneService/GetScene",
        "geospatial.v1.SceneService/ResolveScene",
        "geospatial.v1.TileService/GetTile",
    ];

    private static readonly (string Service, IReadOnlyList<string> Methods)[] ClientRetryLists =
    [
        (HonuaSharedGrpcChannel.FeatureServiceName, HonuaSharedGrpcChannel.RetryableFeatureMethods),
        (HonuaSharedGrpcChannel.ProcessServiceName, HonuaSharedGrpcChannel.RetryableProcessMethods),
        (HonuaSharedGrpcChannel.SceneServiceName, HonuaSharedGrpcChannel.RetryableSceneMethods),
        (HonuaSharedGrpcChannel.TileServiceName, HonuaSharedGrpcChannel.RetryableTileMethods),
    ];

    public static TheoryData<string> MethodsThatMayWrite()
    {
        var methods = new TheoryData<string>();
        foreach (var method in ServiceMethods().Where(method => !ReadMethods.Contains(method)))
        {
            methods.Add(method);
        }

        return methods;
    }

    [Fact]
    public void ReadMethods_AllExistInThePublishedServices()
        => Assert.Empty(ReadMethods.Except(ServiceMethods()));

    [Theory]
    [MemberData(nameof(MethodsThatMayWrite))]
    public async Task MethodThatMayWrite_ServerFailure_IsSentOnce(string method)
    {
        foreach (var status in new[] { StatusCode.Unavailable, StatusCode.Internal, StatusCode.Unknown })
        {
            await AssertSentOnceAsync(method, status);
        }
    }

    private async Task AssertSentOnceAsync(string method, StatusCode status)
    {
        await using var shared = new HonuaSharedGrpcChannel(Options.Create(ClientOptions()));
        Assert.Equal(1, await CountServerCallsAsync(shared.Channel, method, status));

        foreach (var (service, methods) in ClientRetryLists)
        {
            using var channel = HonuaGrpcChannelFactory.Create(
                ClientOptions(), HonuaGrpcClientSupport.BuildServiceConfig(ClientOptions(), service, methods));
            Assert.Equal(1, await CountServerCallsAsync(channel, method, status));
        }
    }

    [Theory]
    [InlineData(StatusCode.Unavailable)]
    [InlineData(StatusCode.Internal)]
    [InlineData(StatusCode.Unknown)]
    public async Task QueryFeatures_ServerFailure_IsRetriedUpToTheAttemptLimit(StatusCode status)
    {
        await using var shared = new HonuaSharedGrpcChannel(Options.Create(ClientOptions()));

        Assert.Equal(MaxAttempts, await CountServerCallsAsync(shared.Channel, "geospatial.v1.FeatureService/QueryFeatures", status));
    }

    private static IEnumerable<string> ServiceMethods()
        => typeof(Proto.FeatureService).Assembly.GetExportedTypes()
            .Select(type => type.GetProperty("Descriptor", BindingFlags.Public | BindingFlags.Static))
            .Where(property => property?.PropertyType == typeof(ServiceDescriptor))
            .Select(property => (ServiceDescriptor)property!.GetValue(null)!)
            .SelectMany(service => service.Methods.Select(method => $"{service.FullName}/{method.Name}"));

    private HonuaGrpcClientOptions ClientOptions()
        => new() { BaseAddress = server.NativeAddress, EnableRetry = true, MaxRetryAttempts = MaxAttempts };

    private async Task<int> CountServerCallsAsync(GrpcChannel channel, string fullMethodName, StatusCode status)
    {
        var scope = Guid.NewGuid().ToString("N");
        var parts = fullMethodName.Split('/');
        var bytes = Marshallers.Create(static (byte[] payload) => payload, static payload => payload);
        var method = new Method<byte[], byte[]>(MethodType.Unary, parts[0], parts[1], bytes, bytes);
        var headers = new Metadata
        {
            { FailingGrpcEndpoint.ScopeHeader, scope },
            { FailingGrpcEndpoint.StatusHeader, status.ToString("D") },
        };

        using var call = channel.CreateCallInvoker().AsyncUnaryCall(method, host: null, new CallOptions(headers), []);
        var failure = await Assert.ThrowsAsync<RpcException>(() => call.ResponseAsync);

        Assert.Equal(status, failure.StatusCode);
        return server.Failing.CallsReceived(scope, $"/{fullMethodName}");
    }
}
