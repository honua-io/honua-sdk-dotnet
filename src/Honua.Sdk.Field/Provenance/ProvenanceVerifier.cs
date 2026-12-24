// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

namespace Honua.Sdk.Field.Provenance;

/// <summary>Verifies signed capture provenance manifests, algorithm policies, and optional content hashes.</summary>
public static class ProvenanceVerifier
{
    /// <summary>Verifies a manifest signature against the signer's public key using the manifest's declared algorithm.</summary>
    public static ProvenanceVerification VerifySignature(SignedProvenance? provenance, byte[] publicKey)
        => VerifySignatureCore(provenance, publicKey, options: null);

    /// <summary>Verifies a manifest signature against a public key and enforces an algorithm acceptance policy.</summary>
    public static ProvenanceVerification VerifySignature(
        SignedProvenance? provenance,
        byte[] publicKey,
        ProvenanceVerificationOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        ProvenanceVerificationOptions.ValidateAlgorithmPolicy(options.AllowedAlgorithms, nameof(options));
        return VerifySignatureCore(provenance, publicKey, options);
    }

    /// <summary>Verifies both the manifest signature and that supplied content matches the manifest digest.</summary>
    public static ProvenanceVerification Verify(SignedProvenance? provenance, byte[] content, byte[] publicKey)
    {
        ArgumentNullException.ThrowIfNull(content);

        var signatureResult = VerifySignature(provenance, publicKey);
        if (!signatureResult.IsValid || provenance is null)
        {
            return signatureResult;
        }

        return VerifyContentHash(provenance, content);
    }

    /// <summary>Verifies the manifest signature, algorithm policy, and content digest using a policy-bound verification key.</summary>
    public static ProvenanceVerification Verify(
        SignedProvenance? provenance,
        byte[] content,
        ProvenanceVerificationKey verificationKey)
    {
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(verificationKey);

        var signatureResult = VerifySignatureCore(provenance, verificationKey.PublicKeyBytes, verificationKey.Options);
        if (!signatureResult.IsValid || provenance is null)
        {
            return signatureResult;
        }

        return VerifyContentHash(provenance, content);
    }

    private static ProvenanceVerification VerifySignatureCore(
        SignedProvenance? provenance,
        byte[] publicKey,
        ProvenanceVerificationOptions? options)
    {
        ArgumentNullException.ThrowIfNull(publicKey);

        if (provenance?.Manifest is null
            || string.IsNullOrEmpty(provenance.SignatureBase64)
            || !ProvenanceSignatureAlgorithms.IsDefined(provenance.Algorithm))
        {
            return new ProvenanceVerification(ProvenanceStatus.Malformed);
        }

        byte[] signature;
        try
        {
            signature = Convert.FromBase64String(provenance.SignatureBase64);
        }
        catch (FormatException)
        {
            return new ProvenanceVerification(ProvenanceStatus.Malformed);
        }

        if (options is not null && !options.IsAllowed(provenance.Algorithm))
        {
            return new ProvenanceVerification(ProvenanceStatus.AlgorithmNotAllowed);
        }

        if (CanonicalText.TryRead(provenance.Manifest.ToCanonicalBytes) is not { } manifest)
        {
            return new ProvenanceVerification(ProvenanceStatus.Malformed);
        }

        var input = new ProvenanceSignatureInput(manifest, signature, publicKey);
        var ok = ProvenanceSignatureAlgorithms.Verify(input, provenance.Algorithm);
        return new ProvenanceVerification(ok ? ProvenanceStatus.Valid : ProvenanceStatus.SignatureInvalid);
    }

    private static ProvenanceVerification VerifyContentHash(SignedProvenance provenance, byte[] content)
        => ContentHash.Matches(content, provenance.Manifest.ContentSha256)
            ? new ProvenanceVerification(ProvenanceStatus.Valid)
            : new ProvenanceVerification(ProvenanceStatus.ContentMismatch);
}
