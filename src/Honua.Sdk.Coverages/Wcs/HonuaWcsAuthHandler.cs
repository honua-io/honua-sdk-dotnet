// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Abstractions.Authentication;
using Microsoft.Extensions.Options;

namespace Honua.Sdk.Coverages.Wcs;

internal sealed class HonuaWcsAuthHandler : HonuaAuthHandler<HonuaWcsClientOptions>
{
    public HonuaWcsAuthHandler(IOptions<HonuaWcsClientOptions> options)
        : base(options.Value, "wcs", HonuaWcsClientOptions.ValidateBaseAddress)
    {
    }
}
