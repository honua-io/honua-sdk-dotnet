// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

namespace Honua.Sdk.Field.Provenance;

/// <summary>Domain-separated composite hybrid Ed25519 and FIPS 204 ML-DSA-65 signing and verification primitives.</summary>
public static class CompositeProvenanceSigning
{
    private static readonly byte[] DomainPrefix = "honua.provenance.composite.ed25519+ml-dsa-65.v1\0"u8.ToArray();

    /// <summary>Domain separation label prepended with a NUL terminator to every composite signing input.</summary>
    public const string DomainSeparator = "honua.provenance.composite.ed25519+ml-dsa-65.v1";

    /// <summary>Fixed byte length of an encoded composite public key (32-byte Ed25519 plus 1952-byte ML-DSA-65).</summary>
    public const int PublicKeySize = Ed25519Signing.KeySize + MlDsa65Signing.PublicKeySize;

    /// <summary>Fixed byte length of an encoded composite private key using an expanded ML-DSA-65 private key.</summary>
    public const int PrivateKeySize = Ed25519Signing.KeySize + MlDsa65Signing.PrivateKeySize;

    /// <summary>Fixed byte length of an encoded composite private key using a 32-byte ML-DSA-65 seed.</summary>
    public const int SeedPrivateKeySize = Ed25519Signing.KeySize + MlDsa65Signing.SeedSize;

    /// <summary>Fixed byte length of an encoded composite signature (64-byte Ed25519 plus 3309-byte ML-DSA-65).</summary>
    public const int SignatureSize = Ed25519Signing.SignatureSize + MlDsa65Signing.SignatureSize;

    /// <summary>Generates a fresh composite Ed25519 and ML-DSA-65 private and public key pair.</summary>
    public static (byte[] PrivateKey, byte[] PublicKey) GenerateKeyPair()
    {
        var (edPrivate, edPublic) = Ed25519Signing.GenerateKeyPair();
        var (mlPrivate, mlPublic) = MlDsa65Signing.GenerateKeyPair();
        return (EncodePrivateKey(edPrivate, mlPrivate), EncodePublicKey(edPublic, mlPublic));
    }

    /// <summary>Encodes an Ed25519 and ML-DSA-65 public key pair into the fixed 1984-byte composite layout.</summary>
    public static byte[] EncodePublicKey(byte[] ed25519PublicKey, byte[] mlDsa65PublicKey)
    {
        ArgumentNullException.ThrowIfNull(ed25519PublicKey);
        ArgumentNullException.ThrowIfNull(mlDsa65PublicKey);
        if (ed25519PublicKey.Length != Ed25519Signing.KeySize)
        {
            throw new ArgumentException($"Ed25519 public keys must be exactly {Ed25519Signing.KeySize} bytes.", nameof(ed25519PublicKey));
        }

        if (mlDsa65PublicKey.Length != MlDsa65Signing.PublicKeySize)
        {
            throw new ArgumentException($"ML-DSA-65 public keys must be exactly {MlDsa65Signing.PublicKeySize} bytes.", nameof(mlDsa65PublicKey));
        }

        return Concatenate(ed25519PublicKey, mlDsa65PublicKey);
    }

    /// <summary>Splits a 1984-byte composite public key into its Ed25519 and ML-DSA-65 component public keys.</summary>
    public static (byte[] Ed25519PublicKey, byte[] MlDsa65PublicKey) SplitPublicKey(byte[] compositePublicKey)
    {
        ArgumentNullException.ThrowIfNull(compositePublicKey);
        if (compositePublicKey.Length != PublicKeySize)
        {
            throw new ArgumentException($"Composite public keys must be exactly {PublicKeySize} bytes.", nameof(compositePublicKey));
        }

        return SplitAt(compositePublicKey, Ed25519Signing.KeySize);
    }

    /// <summary>Encodes an Ed25519 and ML-DSA-65 private key pair into a composite private key buffer.</summary>
    public static byte[] EncodePrivateKey(byte[] ed25519PrivateKey, byte[] mlDsa65PrivateKey)
    {
        ArgumentNullException.ThrowIfNull(ed25519PrivateKey);
        ArgumentNullException.ThrowIfNull(mlDsa65PrivateKey);
        if (ed25519PrivateKey.Length != Ed25519Signing.KeySize)
        {
            throw new ArgumentException($"Ed25519 private keys must be exactly {Ed25519Signing.KeySize} bytes.", nameof(ed25519PrivateKey));
        }

        if (mlDsa65PrivateKey.Length is not (MlDsa65Signing.PrivateKeySize or MlDsa65Signing.SeedSize))
        {
            throw new ArgumentException(
                $"ML-DSA-65 private keys must be {MlDsa65Signing.PrivateKeySize} bytes or a {MlDsa65Signing.SeedSize}-byte seed.",
                nameof(mlDsa65PrivateKey));
        }

        return Concatenate(ed25519PrivateKey, mlDsa65PrivateKey);
    }

    /// <summary>Splits a composite private key into its Ed25519 and ML-DSA-65 component private keys.</summary>
    public static (byte[] Ed25519PrivateKey, byte[] MlDsa65PrivateKey) SplitPrivateKey(byte[] compositePrivateKey)
    {
        ArgumentNullException.ThrowIfNull(compositePrivateKey);
        if (compositePrivateKey.Length is not (PrivateKeySize or SeedPrivateKeySize))
        {
            throw new ArgumentException(
                $"Composite private keys must be {PrivateKeySize} or {SeedPrivateKeySize} bytes.",
                nameof(compositePrivateKey));
        }

        return SplitAt(compositePrivateKey, Ed25519Signing.KeySize);
    }

    /// <summary>Encodes an Ed25519 and ML-DSA-65 signature pair into the fixed 3373-byte composite layout.</summary>
    public static byte[] EncodeSignature(byte[] ed25519Signature, byte[] mlDsa65Signature)
    {
        ArgumentNullException.ThrowIfNull(ed25519Signature);
        ArgumentNullException.ThrowIfNull(mlDsa65Signature);
        if (ed25519Signature.Length != Ed25519Signing.SignatureSize)
        {
            throw new ArgumentException($"Ed25519 signatures must be exactly {Ed25519Signing.SignatureSize} bytes.", nameof(ed25519Signature));
        }

        if (mlDsa65Signature.Length != MlDsa65Signing.SignatureSize)
        {
            throw new ArgumentException($"ML-DSA-65 signatures must be exactly {MlDsa65Signing.SignatureSize} bytes.", nameof(mlDsa65Signature));
        }

        return Concatenate(ed25519Signature, mlDsa65Signature);
    }

    /// <summary>Splits a 3373-byte composite signature into its Ed25519 and ML-DSA-65 component signatures.</summary>
    public static (byte[] Ed25519Signature, byte[] MlDsa65Signature) SplitSignature(byte[] compositeSignature)
    {
        ArgumentNullException.ThrowIfNull(compositeSignature);
        if (compositeSignature.Length != SignatureSize)
        {
            throw new ArgumentException($"Composite signatures must be exactly {SignatureSize} bytes.", nameof(compositeSignature));
        }

        return SplitAt(compositeSignature, Ed25519Signing.SignatureSize);
    }

    /// <summary>Derives the 1984-byte composite public key from a composite private key.</summary>
    public static byte[] PublicKeyFromPrivate(byte[] privateKey)
    {
        var (edPrivate, mlPrivate) = SplitPrivateKey(privateKey);
        var edPublic = Ed25519Signing.PublicKeyFromPrivate(edPrivate);
        var mlPublic = MlDsa65Signing.PublicKeyFromPrivate(mlPrivate);
        return EncodePublicKey(edPublic, mlPublic);
    }

    /// <summary>Returns whether a byte buffer is a structurally valid 1984-byte composite public key.</summary>
    public static bool IsValidPublicKey(byte[]? publicKey)
    {
        if (publicKey is null || publicKey.Length != PublicKeySize)
        {
            return false;
        }

        var (_, mlPublic) = SplitAt(publicKey, Ed25519Signing.KeySize);
        return MlDsa65Signing.IsValidPublicKey(mlPublic);
    }

    /// <summary>Signs a message with both Ed25519 and ML-DSA-65 over the domain-separated composite input.</summary>
    public static byte[] Sign(byte[] message, byte[] privateKey)
    {
        ArgumentNullException.ThrowIfNull(message);
        var (edPrivate, mlPrivate) = SplitPrivateKey(privateKey);
        var domainMessage = BuildDomainSeparatedInput(message);
        var edSignature = Ed25519Signing.Sign(domainMessage, edPrivate);
        var mlSignature = MlDsa65Signing.Sign(domainMessage, mlPrivate);
        return EncodeSignature(edSignature, mlSignature);
    }

    /// <summary>Verifies a composite signature, returning true only when both Ed25519 and ML-DSA-65 verify.</summary>
    public static bool Verify(byte[] message, byte[] signature, byte[] publicKey)
    {
        ArgumentNullException.ThrowIfNull(message);
        ArgumentNullException.ThrowIfNull(signature);
        ArgumentNullException.ThrowIfNull(publicKey);
        if (publicKey.Length != PublicKeySize || signature.Length != SignatureSize)
        {
            return false;
        }

        var (edPublic, mlPublic) = SplitAt(publicKey, Ed25519Signing.KeySize);
        var (edSignature, mlSignature) = SplitAt(signature, Ed25519Signing.SignatureSize);
        var domainMessage = BuildDomainSeparatedInput(message);
        var edValid = Ed25519Signing.Verify(domainMessage, edSignature, edPublic);
        var mlValid = MlDsa65Signing.Verify(domainMessage, mlSignature, mlPublic);
        return edValid && mlValid;
    }

    internal static byte[] BuildDomainSeparatedInput(byte[] message)
        => Concatenate(DomainPrefix, message);

    private static byte[] Concatenate(byte[] first, byte[] second)
    {
        var combined = new byte[first.Length + second.Length];
        Buffer.BlockCopy(first, 0, combined, 0, first.Length);
        Buffer.BlockCopy(second, 0, combined, first.Length, second.Length);
        return combined;
    }

    private static (byte[] First, byte[] Second) SplitAt(byte[] combined, int firstLength)
    {
        var first = new byte[firstLength];
        var second = new byte[combined.Length - firstLength];
        Buffer.BlockCopy(combined, 0, first, 0, firstLength);
        Buffer.BlockCopy(combined, firstLength, second, 0, second.Length);
        return (first, second);
    }
}
