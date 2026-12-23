// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

namespace Honua.Sdk.Grpc;

internal readonly record struct HonuaGrpcCall(string Method, HonuaGrpcClientOptions Options, string? ChannelTarget)
{
    public bool IsStream => Method is "QueryFeaturesStream" or "ExecutePlanStream" or "StreamTiles";

    public string Server => ChannelTarget ?? Options.BaseAddress?.GetLeftPart(UriPartial.Authority) ?? "the server";
}
