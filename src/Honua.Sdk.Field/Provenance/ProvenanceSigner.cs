// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

namespace Honua.Sdk.Field.Provenance;

/// <summary>Signs capture provenance manifests using a raw Ed25519 private key.</summary>
public static class ProvenanceSigner
{
    /// <summary>Signs a capture provenance manifest with a raw 32-byte Ed25519 private key.</summary>
    public static SignedProvenance Sign(CaptureProvenance manifest, byte[] privateKey)
    {
        ArgumentNullException.ThrowIfNull(manifest);
        ArgumentException.ThrowIfNullOrWhiteSpace(manifest.ContentSha256);
        ArgumentException.ThrowIfNullOrWhiteSpace(manifest.CapturingUserId);
        ArgumentException.ThrowIfNullOrWhiteSpace(manifest.DeviceId);
        ArgumentNullException.ThrowIfNull(privateKey);

        var signature = Ed25519Signing.Sign(manifest.ToCanonicalBytes(), privateKey);
        return new SignedProvenance(manifest, Convert.ToBase64String(signature));
    }
}
