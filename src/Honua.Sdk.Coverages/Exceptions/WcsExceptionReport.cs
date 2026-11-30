// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

namespace Honua.Sdk.Coverages.Exceptions;

/// <summary>Parsed OGC WCS or OWS ExceptionReport payload.</summary>
public sealed record WcsExceptionReport
{
    /// <summary>OGC exception code reported by the server.</summary>
    public required string ExceptionCode { get; init; }

    /// <summary>Human-readable exception text from the server.</summary>
    public string? ExceptionText { get; init; }

    /// <summary>Optional locator identifying the offending parameter.</summary>
    public string? Locator { get; init; }
}
