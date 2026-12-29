// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Grpc;
using Honua.Sdk.Grpc.Models;

namespace Honua.Sdk.MetaSmoke.Tests.Failures;

internal static class GrpcClientCalls
{
    public static readonly IReadOnlyDictionary<string, Func<RestClientHost, Task>> Reads = new Dictionary<string, Func<RestClientHost, Task>>
    {
        ["Features"] = host => host.Client<HonuaGrpcClient>()
            .QueryFeaturesAsync(new QueryFeaturesRequest { ServiceId = "parcels", LayerId = 0 }, host.Caller),
        ["Processes"] = host => host.Client<HonuaProcessGrpcClient>().GetJobAsync("job", host.Caller),
        ["Scenes"] = host => host.Client<HonuaSceneGrpcClient>().GetSceneAsync("city", cancellationToken: host.Caller),
    };
}
