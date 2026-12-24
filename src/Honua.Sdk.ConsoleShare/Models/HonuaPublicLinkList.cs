// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Text.Json.Serialization;
using Honua.Sdk.Abstractions.Console.Share;

namespace Honua.Sdk.ConsoleShare.Models;

internal sealed record HonuaPublicLinkList
{
    [JsonPropertyName("tokens")]
    public required IReadOnlyList<HonuaPublicLink> Links { get; init; }
}
