// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

namespace Honua.Sdk.Field.Provenance;

/// <summary>Signs capture provenance manifests using Ed25519, ML-DSA-65, or composite hybrid keys.</summary>
public static class ProvenanceSigner
{
    /// <summary>Signs a capture provenance manifest with a raw 32-byte Ed25519 private key.</summary>
    public static SignedProvenance Sign(CaptureProvenance manifest, byte[] privateKey)
        => Sign(manifest, privateKey, ProvenanceSignatureAlgorithm.Ed25519);

    /// <summary>Signs a capture provenance manifest using the specified signature algorithm and private key.</summary>
    public static SignedProvenance Sign(
        CaptureProvenance manifest,
        byte[] privateKey,
        ProvenanceSignatureAlgorithm algorithm)
    {
        ValidateManifest(manifest);
        ProvenanceSignatureAlgorithms.ValidatePrivateKey(privateKey, algorithm, nameof(privateKey));

        var signature = ProvenanceSignatureAlgorithms.Sign(manifest.ToCanonicalBytes(), privateKey, algorithm);
        return new SignedProvenance(manifest, Convert.ToBase64String(signature)) { Algorithm = algorithm };
    }

    /// <summary>Signs a capture provenance manifest with a typed algorithm-bound signing key.</summary>
    public static SignedProvenance Sign(CaptureProvenance manifest, ProvenanceSigningKey signingKey)
    {
        ValidateManifest(manifest);
        ArgumentNullException.ThrowIfNull(signingKey);

        var signature = signingKey.Sign(manifest.ToCanonicalBytes());
        return new SignedProvenance(manifest, Convert.ToBase64String(signature)) { Algorithm = signingKey.Algorithm };
    }

    private static void ValidateManifest(CaptureProvenance manifest)
    {
        ArgumentNullException.ThrowIfNull(manifest);
        ArgumentException.ThrowIfNullOrWhiteSpace(manifest.ContentSha256);
        ArgumentException.ThrowIfNullOrWhiteSpace(manifest.CapturingUserId);
        ArgumentException.ThrowIfNullOrWhiteSpace(manifest.DeviceId);
    }
}
