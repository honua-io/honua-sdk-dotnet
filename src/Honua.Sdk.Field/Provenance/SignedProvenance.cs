// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

namespace Honua.Sdk.Field.Provenance;

/// <summary>A capture provenance manifest paired with its Base64 Ed25519 signature.</summary>
public sealed record SignedProvenance(CaptureProvenance Manifest, string SignatureBase64);

/// <summary>Outcome of verifying a signed capture provenance manifest.</summary>
public enum ProvenanceStatus
{
    /// <summary>Signature is valid and any supplied content matches its digest.</summary>
    Valid,

    /// <summary>Signature does not verify against the manifest under the supplied public key.</summary>
    SignatureInvalid,

    /// <summary>Signature is valid but supplied content does not match the manifest digest.</summary>
    ContentMismatch,

    /// <summary>Manifest or signature encoding is structurally unusable.</summary>
    Malformed,
}

/// <summary>Result of verifying a signed capture provenance manifest.</summary>
public sealed record ProvenanceVerification(ProvenanceStatus Status)
{
    /// <summary>Whether the provenance verification succeeded.</summary>
    public bool IsValid => Status == ProvenanceStatus.Valid;
}
