// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Grpc.Net.Client;
using Grpc.Net.Client.Configuration;
using Microsoft.Extensions.Options;

namespace Honua.Sdk.Grpc;

internal sealed class HonuaSharedGrpcChannel : IDisposable, IAsyncDisposable
{
    internal const string FeatureServiceName = "geospatial.v1.FeatureService";
    internal const string ProcessServiceName = "geospatial.v1.ProcessService";
    internal const string SceneServiceName = "geospatial.v1.SceneService";
    internal const string TileServiceName = "geospatial.v1.TileService";

    internal static readonly IReadOnlyList<string> RetryableFeatureMethods =
    [
        "QueryFeatures",
        "DownloadReplicaPage",
        "QueryFeaturesStream",
        "DescribeService",
        "DescribeLayer",
        "QueryRelatedRecords",
        "ListAttachments",
        "GetAttachmentUrl",
    ];

    internal static readonly IReadOnlyList<string> RetryableProcessMethods =
    [
        "ValidatePlan",
        "DryRunPlan",
        "GetJob",
        "GetJobResult",
    ];

    internal static readonly IReadOnlyList<string> RetryableSceneMethods =
    [
        "ListScenes",
        "GetScene",
        "ResolveScene",
    ];

    internal static readonly IReadOnlyList<string> RetryableTileMethods =
    [
        "GetTile",
    ];

    private static readonly (string ServiceName, IReadOnlyList<string> Methods)[] RetryableServiceMethods =
    [
        (FeatureServiceName, RetryableFeatureMethods),
        (ProcessServiceName, RetryableProcessMethods),
        (SceneServiceName, RetryableSceneMethods),
    ];

    public HonuaSharedGrpcChannel(IOptions<HonuaGrpcClientOptions> options)
    {
        ArgumentNullException.ThrowIfNull(options);
        Options = options.Value;
        Channel = HonuaGrpcChannelFactory.Create(Options, BuildCombinedServiceConfig(Options));
    }

    public GrpcChannel Channel { get; }

    public HonuaGrpcClientOptions Options { get; }

    public void Dispose() => Channel.Dispose();

    public async ValueTask DisposeAsync()
    {
        await Channel.ShutdownAsync().ConfigureAwait(false);
        Channel.Dispose();
    }

    private static ServiceConfig BuildCombinedServiceConfig(HonuaGrpcClientOptions options)
    {
        var combined = new ServiceConfig();
        foreach (var (serviceName, methods) in RetryableServiceMethods)
        {
            var single = HonuaGrpcClientSupport.BuildServiceConfig(options, serviceName, methods);
            foreach (var config in single.MethodConfigs)
            {
                combined.MethodConfigs.Add(config);
            }
        }

        return combined;
    }
}
