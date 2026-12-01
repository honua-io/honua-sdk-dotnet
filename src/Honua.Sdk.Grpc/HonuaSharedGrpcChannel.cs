// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Grpc.Net.Client;
using Grpc.Net.Client.Configuration;
using Microsoft.Extensions.Options;

namespace Honua.Sdk.Grpc;

internal sealed class HonuaSharedGrpcChannel : IDisposable, IAsyncDisposable
{
    private static readonly (string ServiceName, IReadOnlyList<string> Methods)[] RetryableServiceMethods =
    [
        (
            "geospatial.v1.FeatureService",
            [
                "QueryFeatures",
                "DownloadReplicaPage",
                "QueryFeaturesStream",
                "DescribeService",
                "DescribeLayer",
                "QueryRelatedRecords",
                "ListAttachments",
                "GetAttachmentUrl",
            ]
        ),
        (
            "geospatial.v1.ProcessService",
            [
                "ValidatePlan",
                "DryRunPlan",
                "GetJob",
                "GetJobResult",
            ]
        ),
    ];

    public HonuaSharedGrpcChannel(IOptions<HonuaGrpcClientOptions> options)
    {
        ArgumentNullException.ThrowIfNull(options);
        var opts = options.Value;
        var address = HonuaGrpcClientOptions.ParseAndValidateAddress(opts);
        HonuaGrpcClientOptions.ValidateTimeout(opts.Timeout);
        HonuaGrpcClientSupport.ValidateAuthenticationTransport(opts, address);

        var channelOptions = new GrpcChannelOptions
        {
            UnsafeUseInsecureChannelCallCredentials =
                HonuaGrpcClientSupport.HasCredentials(opts) && HonuaGrpcClientOptions.IsLocalDevelopmentHttp(address),
            ServiceConfig = BuildCombinedServiceConfig(opts),
        };
        if (opts.PrimaryHttpMessageHandlerFactory is { } primaryHandlerFactory)
        {
            channelOptions.HttpHandler = primaryHandlerFactory();
        }

        Channel = GrpcChannel.ForAddress(address, channelOptions);
        Options = opts;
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
