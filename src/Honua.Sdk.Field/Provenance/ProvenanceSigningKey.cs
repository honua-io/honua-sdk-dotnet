// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

namespace Honua.Sdk.Field.Provenance;

/// <summary>Pairs a provenance private key with its signature algorithm.</summary>
public sealed class ProvenanceSigningKey
{
    private readonly byte[] privateKey;

    /// <summary>Creates a signing key binding raw private key bytes to a signature algorithm.</summary>
    public ProvenanceSigningKey(
        byte[] privateKey,
        ProvenanceSignatureAlgorithm algorithm = ProvenanceSignatureAlgorithm.Ed25519)
    {
        ProvenanceSignatureAlgorithms.ValidatePrivateKey(privateKey, algorithm, nameof(privateKey));
        this.privateKey = (byte[])privateKey.Clone();
        Algorithm = algorithm;
    }

    /// <summary>Signature algorithm associated with this signing key.</summary>
    public ProvenanceSignatureAlgorithm Algorithm { get; }

    /// <summary>Derives the encoded public key corresponding to this signing key.</summary>
    public byte[] GetPublicKey()
        => ProvenanceSignatureAlgorithms.PublicKeyFromPrivate(privateKey, Algorithm);

    internal byte[] Sign(byte[] message)
        => ProvenanceSignatureAlgorithms.Sign(message, privateKey, Algorithm);
}

/// <summary>Algorithm policy controlling which signature algorithms a provenance verifier accepts.</summary>
public sealed record ProvenanceVerificationOptions
{
    /// <summary>Optional allowlist of accepted signature algorithms, or null to permit all supported algorithms.</summary>
    public IReadOnlyCollection<ProvenanceSignatureAlgorithm>? AllowedAlgorithms { get; init; }

    /// <summary>Whether verification requires a post-quantum or composite hybrid signature algorithm.</summary>
    public bool RequirePostQuantum { get; init; }

    /// <summary>Returns whether the supplied algorithm satisfies this verification policy.</summary>
    public bool IsAllowed(ProvenanceSignatureAlgorithm algorithm)
        => RequirePostQuantum
            ? IsPostQuantumAlgorithmAllowed(algorithm, AllowedAlgorithms)
            : IsAlgorithmAllowedByAllowlist(algorithm, AllowedAlgorithms);

    internal static void ValidateAlgorithmPolicy(
        IReadOnlyCollection<ProvenanceSignatureAlgorithm>? allowedAlgorithms,
        string paramName)
    {
        if (allowedAlgorithms is null)
        {
            return;
        }

        if (allowedAlgorithms.Count == 0)
        {
            throw new ArgumentException("AllowedAlgorithms cannot be empty when specified.", paramName);
        }

        foreach (var algorithm in allowedAlgorithms)
        {
            if (!ProvenanceSignatureAlgorithms.IsDefined(algorithm))
            {
                throw new ArgumentException($"Unsupported provenance signature algorithm '{algorithm}'.", paramName);
            }
        }
    }

    internal static bool IsPostQuantumAlgorithmAllowed(
        ProvenanceSignatureAlgorithm algorithm,
        IReadOnlyCollection<ProvenanceSignatureAlgorithm>? allowedAlgorithms)
        => algorithm.IsPostQuantum() && IsAlgorithmAllowedByAllowlist(algorithm, allowedAlgorithms);

    internal static bool IsAlgorithmAllowedByAllowlist(
        ProvenanceSignatureAlgorithm algorithm,
        IReadOnlyCollection<ProvenanceSignatureAlgorithm>? allowedAlgorithms)
        => ProvenanceSignatureAlgorithms.IsDefined(algorithm)
            && (allowedAlgorithms is null || allowedAlgorithms.Contains(algorithm));
}

/// <summary>Pairs a provenance public key with an algorithm policy for single-manifest verification.</summary>
public sealed class ProvenanceVerificationKey
{
    private readonly byte[] publicKey;

    /// <summary>Creates a verification key binding public key bytes to optional algorithm policy constraints.</summary>
    public ProvenanceVerificationKey(byte[] publicKey, ProvenanceVerificationOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(publicKey);
        if (options is not null)
        {
            ProvenanceVerificationOptions.ValidateAlgorithmPolicy(options.AllowedAlgorithms, nameof(options));
        }

        this.publicKey = (byte[])publicKey.Clone();
        Options = options ?? new ProvenanceVerificationOptions();
    }

    /// <summary>Creates a verification key pinned strictly to a single expected signature algorithm.</summary>
    public ProvenanceVerificationKey(byte[] publicKey, ProvenanceSignatureAlgorithm expectedAlgorithm)
    {
        ArgumentNullException.ThrowIfNull(publicKey);
        var expectedSize = expectedAlgorithm.GetPublicKeySize();
        if (publicKey.Length != expectedSize)
        {
            throw new ArgumentException(
                $"Public keys for {expectedAlgorithm.ToWireId()} must be exactly {expectedSize} bytes.",
                nameof(publicKey));
        }

        this.publicKey = (byte[])publicKey.Clone();
        Options = new ProvenanceVerificationOptions { AllowedAlgorithms = [expectedAlgorithm] };
    }

    /// <summary>Algorithm policy enforced when verifying against this key.</summary>
    public ProvenanceVerificationOptions Options { get; }

    internal byte[] PublicKeyBytes => publicKey;
}
