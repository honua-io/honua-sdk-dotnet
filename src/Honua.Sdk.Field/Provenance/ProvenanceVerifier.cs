// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

namespace Honua.Sdk.Field.Provenance;

/// <summary>Verifies signed capture provenance manifests and optional content hashes.</summary>
public static class ProvenanceVerifier
{
    /// <summary>Verifies a manifest signature against the signer's raw 32-byte Ed25519 public key.</summary>
    public static ProvenanceVerification VerifySignature(SignedProvenance? provenance, byte[] publicKey)
    {
        ArgumentNullException.ThrowIfNull(publicKey);

        if (provenance?.Manifest is null || string.IsNullOrEmpty(provenance.SignatureBase64))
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

        var ok = Ed25519Signing.Verify(provenance.Manifest.ToCanonicalBytes(), signature, publicKey);
        return new ProvenanceVerification(ok ? ProvenanceStatus.Valid : ProvenanceStatus.SignatureInvalid);
    }

    /// <summary>Verifies both the manifest signature and that supplied content matches the manifest digest.</summary>
    public static ProvenanceVerification Verify(SignedProvenance? provenance, byte[] content, byte[] publicKey)
    {
        ArgumentNullException.ThrowIfNull(content);

        var signatureResult = VerifySignature(provenance, publicKey);
        if (!signatureResult.IsValid)
        {
            return signatureResult;
        }

        return ContentHash.Matches(content, provenance!.Manifest.ContentSha256)
            ? new ProvenanceVerification(ProvenanceStatus.Valid)
            : new ProvenanceVerification(ProvenanceStatus.ContentMismatch);
    }
}
