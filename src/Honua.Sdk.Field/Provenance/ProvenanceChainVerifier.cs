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

    /// <summary>An assertion signature algorithm was not permitted by the verifier's trust options.</summary>
    AlgorithmNotAllowed,
}

/// <summary>Controls which assertions in a provenance chain must be signed by a trusted key.</summary>
public enum ProvenanceTrustPolicy
{
    /// <summary>Only the genesis capture assertion must be signed by a key in the trusted allowlist.</summary>
    GenesisOnly,

    /// <summary>Every assertion in the chain must be signed by a key in the trusted allowlist.</summary>
    EveryStep,
}

/// <summary>Trusted signer public key allowlist, trust scope, and algorithm policy for provenance chain verification.</summary>
public sealed record ProvenanceTrustOptions(
    IReadOnlyCollection<byte[]> TrustedSignerKeys,
    ProvenanceTrustPolicy Policy = ProvenanceTrustPolicy.GenesisOnly)
{
    /// <summary>Optional allowlist of accepted signature algorithms, or null to permit all supported algorithms.</summary>
    public IReadOnlyCollection<ProvenanceSignatureAlgorithm>? AllowedAlgorithms { get; init; }

    /// <summary>Whether every assertion in the chain must use a post-quantum or composite hybrid algorithm.</summary>
    public bool RequirePostQuantum { get; init; }

    /// <summary>Returns whether the supplied signature algorithm satisfies these trust options.</summary>
    public bool IsAlgorithmAllowed(ProvenanceSignatureAlgorithm algorithm)
        => RequirePostQuantum
            ? ProvenanceVerificationOptions.IsPostQuantumAlgorithmAllowed(algorithm, AllowedAlgorithms)
            : ProvenanceVerificationOptions.IsAlgorithmAllowedByAllowlist(algorithm, AllowedAlgorithms);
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
        => VerifyChainCore(chain, trust: null);

    /// <summary>Verifies a provenance chain and anchors signer keys against the supplied trust options.</summary>
    public static ProvenanceChainVerification VerifyChain(ProvenanceChain? chain, ProvenanceTrustOptions trust)
    {
        RequireTrustOptions(trust);
        return VerifyChainCore(chain, trust);
    }

    /// <summary>Verifies internal chain consistency and confirms that supplied bytes match the head content hash.</summary>
    public static ProvenanceChainVerification Verify(ProvenanceChain? chain, byte[] currentContent)
        => VerifyCore(chain, currentContent, trust: null);

    /// <summary>Verifies chain integrity, signer key trust anchoring, and that supplied bytes match the head content hash.</summary>
    public static ProvenanceChainVerification Verify(
        ProvenanceChain? chain,
        byte[] currentContent,
        ProvenanceTrustOptions trust)
    {
        RequireTrustOptions(trust);
        return VerifyCore(chain, currentContent, trust);
    }

    private static void RequireTrustOptions(ProvenanceTrustOptions trust)
    {
        ArgumentNullException.ThrowIfNull(trust);
        ArgumentNullException.ThrowIfNull(trust.TrustedSignerKeys);
        if (trust.TrustedSignerKeys.Count == 0)
        {
            throw new ArgumentException(
                "At least one trusted signer key is required to anchor the chain.",
                nameof(trust));
        }

        ProvenanceVerificationOptions.ValidateAlgorithmPolicy(trust.AllowedAlgorithms, nameof(trust));
    }

    private static ProvenanceChainVerification VerifyCore(
        ProvenanceChain? chain,
        byte[] currentContent,
        ProvenanceTrustOptions? trust)
    {
        ArgumentNullException.ThrowIfNull(currentContent);
        if (chain is null)
        {
            return new ProvenanceChainVerification(ProvenanceChainStatus.Empty);
        }

        var chainResult = VerifyChainCore(chain, trust);
        if (!chainResult.IsValid)
        {
            return chainResult;
        }

        var headIndex = chain.Assertions.Count - 1;
        return ContentHash.Matches(currentContent, chain.HeadContentSha256)
            ? new ProvenanceChainVerification(ProvenanceChainStatus.Valid)
            : new ProvenanceChainVerification(ProvenanceChainStatus.ContentMismatch, headIndex);
    }

    private static ProvenanceChainVerification VerifyChainCore(ProvenanceChain? chain, ProvenanceTrustOptions? trust)
    {
        if (chain is null || chain.Assertions.Count == 0)
        {
            return new ProvenanceChainVerification(ProvenanceChainStatus.Empty);
        }

        string? expectedPriorHash = null;
        for (var i = 0; i < chain.Assertions.Count; i++)
        {
            var failure = VerifyStep(chain.Assertions[i], new StepContext(i, expectedPriorHash, trust));
            if (failure is not null)
            {
                return failure;
            }

            expectedPriorHash = chain.Assertions[i].Assertion.LinkHash();
        }

        return new ProvenanceChainVerification(ProvenanceChainStatus.Valid);
    }

    private static ProvenanceChainVerification? VerifyStep(SignedProvenanceAssertion? link, StepContext context)
    {
        if (link?.Assertion is null
            || string.IsNullOrEmpty(link.SignatureBase64)
            || string.IsNullOrEmpty(link.SignerPublicKeyBase64))
        {
            return new ProvenanceChainVerification(ProvenanceChainStatus.Malformed, context.Index);
        }

        var structureFailure = ValidateStepStructure(link.Assertion, context.Index, context.ExpectedPriorHash);
        if (structureFailure is not null)
        {
            return structureFailure;
        }

        return ValidateStepSignature(link, context.Index, context.Trust);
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
        ProvenanceTrustOptions? trust)
    {
        if (!ProvenanceSignatureAlgorithms.IsDefined(link.Algorithm))
        {
            return new ProvenanceChainVerification(ProvenanceChainStatus.Malformed, index);
        }

        var decoded = DecodeSignatureAndKey(link);
        if (decoded is null)
        {
            return new ProvenanceChainVerification(ProvenanceChainStatus.Malformed, index);
        }

        if (trust is not null && !trust.IsAlgorithmAllowed(link.Algorithm))
        {
            return new ProvenanceChainVerification(ProvenanceChainStatus.AlgorithmNotAllowed, index);
        }

        var (signature, signerKey) = decoded.Value;
        if (CanonicalText.TryRead(link.Assertion.ToCanonicalBytes) is not { } assertion)
        {
            return new ProvenanceChainVerification(ProvenanceChainStatus.Malformed, index);
        }

        var input = new ProvenanceSignatureInput(assertion, signature, signerKey);
        if (!ProvenanceSignatureAlgorithms.Verify(input, link.Algorithm))
        {
            return new ProvenanceChainVerification(ProvenanceChainStatus.SignatureInvalid, index);
        }

        if (trust is not null
            && (index == 0 || trust.Policy == ProvenanceTrustPolicy.EveryStep)
            && !IsTrusted(trust.TrustedSignerKeys, signerKey, link.Algorithm))
        {
            return new ProvenanceChainVerification(ProvenanceChainStatus.UntrustedSigner, index);
        }

        return null;
    }

    private static (byte[] Signature, byte[] SignerKey)? DecodeSignatureAndKey(SignedProvenanceAssertion link)
    {
        try
        {
            return (Convert.FromBase64String(link.SignatureBase64), Convert.FromBase64String(link.SignerPublicKeyBase64));
        }
        catch (FormatException)
        {
            return null;
        }
    }

    private static bool IsTrusted(
        IReadOnlyCollection<byte[]> trustedSignerKeys,
        byte[] signerKey,
        ProvenanceSignatureAlgorithm algorithm)
    {
        var expectedSize = algorithm.GetPublicKeySize();
        if (signerKey.Length != expectedSize)
        {
            return false;
        }

        foreach (var trusted in trustedSignerKeys)
        {
            if (trusted is not null && trusted.Length == expectedSize && trusted.AsSpan().SequenceEqual(signerKey))
            {
                return true;
            }
        }

        return false;
    }

    private sealed record StepContext(int Index, string? ExpectedPriorHash, ProvenanceTrustOptions? Trust);
}
