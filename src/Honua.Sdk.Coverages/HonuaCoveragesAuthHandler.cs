// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Abstractions.Authentication;
using Microsoft.Extensions.Options;

namespace Honua.Sdk.Coverages;

internal sealed class HonuaCoveragesAuthHandler : HonuaAuthHandler<HonuaCoveragesClientOptions>
{
    public HonuaCoveragesAuthHandler(IOptions<HonuaCoveragesClientOptions> options)
        : base(options.Value, "ogc-coverages", HonuaCoveragesClientOptions.ValidateBaseAddress)
    {
    }
}
