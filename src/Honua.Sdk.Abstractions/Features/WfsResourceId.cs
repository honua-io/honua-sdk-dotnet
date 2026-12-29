// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Globalization;

namespace Honua.Sdk.Abstractions.Features;

// WFS resource identifiers are "<namespace prefix>.<type>.<object ID>", or "<type>.<object ID>" on some servers.
internal static class WfsResourceId
{
    public static string RemoveTypePrefix(string id, string? typeName)
    {
        if (typeName?.Trim() is not { Length: > 0 } name)
        {
            return id;
        }

        string[] prefixes = [$"{name.Replace(':', '.')}.", $"{name.Split(':')[^1]}."];
        var prefix = prefixes.FirstOrDefault(candidate => id.StartsWith(candidate, StringComparison.Ordinal));
        return prefix is null ? id : id[prefix.Length..];
    }

    public static long? ReadObjectId(string id, string? typeName)
        => long.TryParse(RemoveTypePrefix(id, typeName), NumberStyles.None, CultureInfo.InvariantCulture, out var objectId)
            ? objectId
            : null;
}
