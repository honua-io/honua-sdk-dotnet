// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Abstractions.Authentication;
using Microsoft.Extensions.Options;

namespace Honua.Sdk.Cog;

internal sealed class HonuaCogAuthHandler : HonuaAuthHandler<HonuaCogClientOptions>
{
    public HonuaCogAuthHandler(IOptions<HonuaCogClientOptions> options)
        : base(options.Value, "cog", HonuaCogClientOptions.ValidateBaseAddress)
    {
    }
}
