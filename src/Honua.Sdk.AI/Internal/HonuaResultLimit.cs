// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Text.Json;

namespace Honua.Sdk.AI.Internal;

internal readonly record struct HonuaResultLimit(int Applied, bool IsRequested)
{
    internal static HonuaResultLimit Read(IReadOnlyDictionary<string, JsonElement> arguments, string key, (int Default, int Maximum) bounds)
    {
        var requested = HonuaToolArgParser.OptionalPositiveIntNullable(arguments, key);
        return new HonuaResultLimit(Math.Min(requested ?? bounds.Default, bounds.Maximum), requested is not null);
    }

    internal bool ShortensReceived(int receivedCount) => receivedCount > Applied && !IsRequested;

    // A caller that got the number of rows it asked for has its whole answer, even when more rows exist.
    internal bool ShortensWhenMoreExist(int receivedCount) => !IsRequested || receivedCount < Applied;
}
