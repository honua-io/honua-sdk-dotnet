// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Abstractions.Authentication;
using Microsoft.Extensions.Options;

namespace Honua.Sdk.OgcFeatures.Temporal;

internal sealed class HonuaTemporalAuthHandler : HonuaAuthHandler<HonuaTemporalClientOptions>
{
    public HonuaTemporalAuthHandler(IOptions<HonuaTemporalClientOptions> options)
        : base(options.Value, "temporal", HonuaTemporalClientOptions.ValidateBaseAddress)
    {
    }
}
