// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Abstractions.Http;

namespace Honua.Sdk.Grpc;

internal readonly record struct HonuaGrpcCall(string Method, HonuaGrpcClientOptions Options, string? ChannelTarget)
{
    public bool IsStream => Method is "QueryFeaturesStream" or "ExecutePlanStream" or "StreamTiles";

    public string Server => ChannelTarget
        ?? (Options.BaseAddress is { } address ? HttpTransport.WithoutCredentials(address, UriComponents.SchemeAndServer) : "the server");
}
