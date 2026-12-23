// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Net;
using Honua.Sdk.Cog.Internal;

namespace Honua.Sdk.Cog.PmTiles.Internal;

internal sealed record PmTilesArchiveStart(PmTilesHeader Header, byte[] InitialChunk, PmTilesArchiveVersion Version);

internal sealed record PmTilesArchiveVersion(string? Validator, long? Length)
{
    internal static PmTilesArchiveVersion Of(HttpResponseMessage response) => new(
        CogResponseHeaders.ReadValidator(response),
        response.Content.Headers.ContentRange?.Length
            ?? (response.StatusCode == HttpStatusCode.OK ? response.Content.Headers.ContentLength : null));

    internal bool Contradicts(PmTilesArchiveVersion other)
        => (Validator is not null && other.Validator is not null && Validator != other.Validator)
            || (Length is not null && other.Length is not null && Length != other.Length);
}
