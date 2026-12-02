// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

namespace Honua.Sdk.Field.Provenance;

/// <summary>An ordered, append-only chain of signed provenance assertions for an asset.</summary>
public sealed record ProvenanceChain(IReadOnlyList<SignedProvenanceAssertion> Assertions)
{
    /// <summary>The genesis capture assertion, or null when the chain is empty.</summary>
    public SignedProvenanceAssertion? Genesis => Assertions.Count > 0 ? Assertions[0] : null;

    /// <summary>The most recent assertion, or null when the chain is empty.</summary>
    public SignedProvenanceAssertion? Head => Assertions.Count > 0 ? Assertions[^1] : null;

    /// <summary>The content hash recorded by the head assertion, or null when the chain is empty.</summary>
    public string? HeadContentSha256 => Head?.Assertion.ContentSha256;
}
