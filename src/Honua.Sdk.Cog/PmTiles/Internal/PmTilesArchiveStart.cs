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

    // A validator that appears or disappears also means another version.
    internal bool DiffersFrom(PmTilesArchiveVersion start)
        => Validator != start.Validator || HasOtherLength(start);

    // For an error response, which may leave out the validator of the archive.
    internal bool Contradicts(PmTilesArchiveVersion start)
        => (Validator is not null && Validator != start.Validator) || HasOtherLength(start);

    private bool HasOtherLength(PmTilesArchiveVersion start)
        => Length is not null && start.Length is not null && Length != start.Length;
}
