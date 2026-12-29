// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

namespace Honua.Sdk.AI.Internal;

internal sealed record HonuaAgentClientOrigins
{
    public Uri? SourceFactory { get; init; }

    public Uri? FeatureQuery { get; init; }

    public Uri? FeatureDescriptor { get; init; }

    public Uri? FeatureServer { get; init; }

    public Uri? Scenes { get; init; }

    public Uri? Portal { get; init; }

    public Uri? Catalog { get; init; }

    public Uri? Processes { get; init; }

    public Uri? Admin { get; init; }
}
