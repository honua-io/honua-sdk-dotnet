// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Abstractions;

namespace Honua.Sdk.Field;

/// <summary>Configuration options for Honua Field HTTP clients (<see cref="Tasks.WorkTaskClient"/> and <see cref="Forms.PublishedFormSubmissionClient"/>).</summary>
public sealed class HonuaFieldClientOptions : HonuaAuthenticatedClientOptionsBase
{
    internal static void Validate(HonuaFieldClientOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        HonuaClientOptionsValidation.ValidateBaseAddress(options.BaseAddress, "Honua Field");
        HonuaClientOptionsValidation.ValidateTimeout(options.Timeout, "Honua Field");
    }

    internal static void ValidateBaseAddress(Uri? baseAddress)
        => HonuaClientOptionsValidation.ValidateBaseAddress(baseAddress, "Honua Field");
}
