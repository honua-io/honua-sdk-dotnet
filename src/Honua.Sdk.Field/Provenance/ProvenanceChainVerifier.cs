// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

namespace Honua.Sdk.Field.Provenance;

/// <summary>Outcome of verifying a hash-linked provenance chain of custody.</summary>
public enum ProvenanceChainStatus
{
    /// <summary>Every assertion signature and link is valid and any supplied content matches the head hash.</summary>
    Valid,

    /// <summary>The chain contained no assertions.</summary>
    Empty,

    /// <summary>An assertion, signature, or signer key encoding was structurally unusable.</summary>
    Malformed,

    /// <summary>An assertion signature did not verify against its declared signer public key.</summary>
    SignatureInvalid,

    /// <summary>An assertion sequence number was out of order.</summary>
    SequenceBroken,

    /// <summary>An assertion prior-hash did not match the preceding link hash.</summary>
    LinkBroken,

    /// <summary>The genesis link was not a capture or a later link claimed to be genesis.</summary>
    GenesisInvalid,

    /// <summary>Signatures and links are intact, but the supplied content does not match the head hash.</summary>
    ContentMismatch,

    /// <summary>A required signer public key was not present in the trusted signer allowlist.</summary>
    UntrustedSigner,
}

/// <summary>Controls which assertions in a provenance chain must be signed by a trusted key.</summary>
public enum ProvenanceTrustPolicy
{
    /// <summary>Only the genesis capture assertion must be signed by a key in the trusted allowlist.</summary>
    GenesisOnly,

    /// <summary>Every assertion in the chain must be signed by a key in the trusted allowlist.</summary>
    EveryStep,
}

/// <summary>Result of verifying a provenance chain, including the first failing assertion index when invalid.</summary>
public sealed record ProvenanceChainVerification(ProvenanceChainStatus Status, int? BreakIndex = null)
{
    /// <summary>Whether the provenance chain passed verification.</summary>
    public bool IsValid => Status == ProvenanceChainStatus.Valid;
}

/// <summary>Verifies hash-linked provenance chains for signature integrity, link continuity, trust anchors, and content hashes.</summary>
public static class ProvenanceChainVerifier
{
    /// <summary>Verifies internal signature and hash-link consistency of a provenance chain without a trust anchor.</summary>
    public static ProvenanceChainVerification VerifyChain(ProvenanceChain? chain)
        => VerifyChainCore(chain, anchor: null);

    /// <summary>Verifies a provenance chain and anchors signer keys against a non-empty trusted key allowlist.</summary>
    public static ProvenanceChainVerification VerifyChain(
        ProvenanceChain? chain,
        IReadOnlyCollection<byte[]> trustedSignerKeys,
        ProvenanceTrustPolicy trustPolicy = ProvenanceTrustPolicy.GenesisOnly)
    {
        RequireTrustedKeys(trustedSignerKeys);
        return VerifyChainCore(chain, new TrustAnchor(trustedSignerKeys, trustPolicy));
    }

    /// <summary>Verifies internal chain consistency and confirms that supplied bytes match the head content hash.</summary>
    public static ProvenanceChainVerification Verify(ProvenanceChain? chain, byte[] currentContent)
        => VerifyCore(chain, currentContent, anchor: null);

    /// <summary>Verifies chain integrity, signer key trust anchoring, and that supplied bytes match the head content hash.</summary>
    public static ProvenanceChainVerification Verify(
        ProvenanceChain? chain,
        byte[] currentContent,
        IReadOnlyCollection<byte[]> trustedSignerKeys,
        ProvenanceTrustPolicy trustPolicy = ProvenanceTrustPolicy.GenesisOnly)
    {
        RequireTrustedKeys(trustedSignerKeys);
        return VerifyCore(chain, currentContent, new TrustAnchor(trustedSignerKeys, trustPolicy));
    }

    private static void RequireTrustedKeys(IReadOnlyCollection<byte[]> trustedSignerKeys)
    {
        ArgumentNullException.ThrowIfNull(trustedSignerKeys);
        if (trustedSignerKeys.Count == 0)
        {
            throw new ArgumentException(
                "At least one trusted signer key is required to anchor the chain.",
                nameof(trustedSignerKeys));
        }
    }

    private static ProvenanceChainVerification VerifyCore(
        ProvenanceChain? chain,
        byte[] currentContent,
        TrustAnchor? anchor)
    {
        ArgumentNullException.ThrowIfNull(currentContent);
        if (chain is null)
        {
            return new ProvenanceChainVerification(ProvenanceChainStatus.Empty);
        }

        var chainResult = VerifyChainCore(chain, anchor);
        if (!chainResult.IsValid)
        {
            return chainResult;
        }

        var headIndex = chain.Assertions.Count - 1;
        return ContentHash.Matches(currentContent, chain.HeadContentSha256)
            ? new ProvenanceChainVerification(ProvenanceChainStatus.Valid)
            : new ProvenanceChainVerification(ProvenanceChainStatus.ContentMismatch, headIndex);
    }

    private static ProvenanceChainVerification VerifyChainCore(ProvenanceChain? chain, TrustAnchor? anchor)
    {
        if (chain is null || chain.Assertions.Count == 0)
        {
            return new ProvenanceChainVerification(ProvenanceChainStatus.Empty);
        }

        string? expectedPriorHash = null;
        for (var i = 0; i < chain.Assertions.Count; i++)
        {
            var failure = VerifyStep(chain.Assertions[i], i, expectedPriorHash, anchor);
            if (failure is not null)
            {
                return failure;
            }

            expectedPriorHash = chain.Assertions[i].Assertion.LinkHash();
        }

        return new ProvenanceChainVerification(ProvenanceChainStatus.Valid);
    }

    private static ProvenanceChainVerification? VerifyStep(
        SignedProvenanceAssertion? link,
        int index,
        string? expectedPriorHash,
        TrustAnchor? anchor)
    {
        if (link?.Assertion is null
            || string.IsNullOrEmpty(link.SignatureBase64)
            || string.IsNullOrEmpty(link.SignerPublicKeyBase64))
        {
            return new ProvenanceChainVerification(ProvenanceChainStatus.Malformed, index);
        }

        var structureFailure = ValidateStepStructure(link.Assertion, index, expectedPriorHash);
        if (structureFailure is not null)
        {
            return structureFailure;
        }

        return ValidateStepSignature(link, index, anchor);
    }

    private static ProvenanceChainVerification? ValidateStepStructure(
        ProvenanceAssertion assertion,
        int index,
        string? expectedPriorHash)
    {
        if (index == 0)
        {
            if (assertion.Action != ProvenanceAction.Capture || assertion.PriorAssertionSha256 is not null)
            {
                return new ProvenanceChainVerification(ProvenanceChainStatus.GenesisInvalid, 0);
            }
        }
        else if (assertion.Action == ProvenanceAction.Capture)
        {
            return new ProvenanceChainVerification(ProvenanceChainStatus.GenesisInvalid, index);
        }

        if (assertion.Sequence != index)
        {
            return new ProvenanceChainVerification(ProvenanceChainStatus.SequenceBroken, index);
        }

        if (index > 0 && !string.Equals(assertion.PriorAssertionSha256, expectedPriorHash, StringComparison.OrdinalIgnoreCase))
        {
            return new ProvenanceChainVerification(ProvenanceChainStatus.LinkBroken, index);
        }

        return null;
    }

    private static ProvenanceChainVerification? ValidateStepSignature(
        SignedProvenanceAssertion link,
        int index,
        TrustAnchor? anchor)
    {
        byte[] signature;
        byte[] signerKey;
        try
        {
            signature = Convert.FromBase64String(link.SignatureBase64);
            signerKey = Convert.FromBase64String(link.SignerPublicKeyBase64);
        }
        catch (FormatException)
        {
            return new ProvenanceChainVerification(ProvenanceChainStatus.Malformed, index);
        }

        if (!Ed25519Signing.Verify(link.Assertion.ToCanonicalBytes(), signature, signerKey))
        {
            return new ProvenanceChainVerification(ProvenanceChainStatus.SignatureInvalid, index);
        }

        if (anchor is not null
            && (index == 0 || anchor.TrustPolicy == ProvenanceTrustPolicy.EveryStep)
            && !IsTrusted(anchor.TrustedSignerKeys, signerKey))
        {
            return new ProvenanceChainVerification(ProvenanceChainStatus.UntrustedSigner, index);
        }

        return null;
    }

    private static bool IsTrusted(IReadOnlyCollection<byte[]> trustedSignerKeys, byte[] signerKey)
    {
        foreach (var trusted in trustedSignerKeys)
        {
            if (trusted is not null && trusted.AsSpan().SequenceEqual(signerKey))
            {
                return true;
            }
        }

        return false;
    }

    private sealed record TrustAnchor(IReadOnlyCollection<byte[]> TrustedSignerKeys, ProvenanceTrustPolicy TrustPolicy);
}
