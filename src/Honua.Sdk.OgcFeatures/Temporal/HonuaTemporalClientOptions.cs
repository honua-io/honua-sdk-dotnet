// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Abstractions;
using Honua.Sdk.Abstractions.Authentication;

namespace Honua.Sdk.OgcFeatures.Temporal;

/// <summary>Configuration options for the Honua temporal history HTTP client.</summary>
public sealed class HonuaTemporalClientOptions : Honua.Sdk.Abstractions.HonuaAuthenticatedClientOptionsBase
{
    internal static void ValidateBaseAddress(Uri? baseAddress)
        => HonuaClientOptionsValidation.ValidateBaseAddress(baseAddress, "Honua Temporal");

    internal static void ValidateTimeout(TimeSpan timeout)
        => HonuaClientOptionsValidation.ValidateTimeout(timeout, "Honua Temporal");
}
