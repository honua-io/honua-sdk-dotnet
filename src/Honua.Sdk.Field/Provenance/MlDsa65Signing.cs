// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Org.BouncyCastle.Crypto;
using Org.BouncyCastle.Crypto.Generators;
using Org.BouncyCastle.Crypto.Parameters;
using Org.BouncyCastle.Crypto.Signers;
using Org.BouncyCastle.Security;

namespace Honua.Sdk.Field.Provenance;

/// <summary>Managed FIPS 204 pure ML-DSA-65 key generation, signing, and verification primitives for capture provenance.</summary>
public static class MlDsa65Signing
{
    /// <summary>Fixed byte length of a FIPS 204 ML-DSA-65 private seed.</summary>
    public const int SeedSize = 32;

    /// <summary>Fixed byte length of a FIPS 204 ML-DSA-65 public key.</summary>
    public const int PublicKeySize = 1952;

    /// <summary>Fixed byte length of a FIPS 204 ML-DSA-65 expanded private key.</summary>
    public const int PrivateKeySize = 4032;

    /// <summary>Fixed byte length of a FIPS 204 ML-DSA-65 signature.</summary>
    public const int SignatureSize = 3309;

    /// <summary>Generates a fresh FIPS 204 ML-DSA-65 private and public key pair.</summary>
    public static (byte[] PrivateKey, byte[] PublicKey) GenerateKeyPair()
    {
        var generator = new MLDsaKeyPairGenerator();
        generator.Init(new MLDsaKeyGenerationParameters(new SecureRandom(), MLDsaParameters.ml_dsa_65));
        var pair = generator.GenerateKeyPair();
        var priv = (MLDsaPrivateKeyParameters)pair.Private;
        var pub = (MLDsaPublicKeyParameters)pair.Public;
        return (priv.GetEncoded(), pub.GetEncoded());
    }

    /// <summary>Deterministically derives a FIPS 204 ML-DSA-65 key pair from a 32-byte seed.</summary>
    public static (byte[] PrivateKey, byte[] PublicKey) GenerateKeyPairFromSeed(byte[] seed)
    {
        ArgumentNullException.ThrowIfNull(seed);
        if (seed.Length != SeedSize)
        {
            throw new ArgumentException($"ML-DSA-65 seeds must be exactly {SeedSize} bytes.", nameof(seed));
        }

        var priv = MLDsaPrivateKeyParameters.FromSeed(MLDsaParameters.ml_dsa_65, seed);
        return (priv.GetEncoded(), priv.GetPublicKey().GetEncoded());
    }

    /// <summary>Derives the 1952-byte public key corresponding to an ML-DSA-65 private key or 32-byte seed.</summary>
    public static byte[] PublicKeyFromPrivate(byte[] privateKey)
        => ParsePrivateKey(privateKey).GetPublicKey().GetEncoded();

    /// <summary>Returns whether a byte buffer is a structurally valid 1952-byte FIPS 204 ML-DSA-65 public key.</summary>
    public static bool IsValidPublicKey(byte[]? publicKey)
    {
        if (publicKey is null || publicKey.Length != PublicKeySize)
        {
            return false;
        }

        try
        {
            _ = MLDsaPublicKeyParameters.FromEncoding(MLDsaParameters.ml_dsa_65, publicKey);
            return true;
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or CryptoException or IndexOutOfRangeException)
        {
            return false;
        }
    }

    /// <summary>Signs a message buffer with a FIPS 204 ML-DSA-65 private key or 32-byte seed.</summary>
    public static byte[] Sign(byte[] message, byte[] privateKey)
    {
        ArgumentNullException.ThrowIfNull(message);
        var keyParameters = ParsePrivateKey(privateKey);
        var signer = new MLDsaSigner(MLDsaParameters.ml_dsa_65, deterministic: false);
        signer.Init(forSigning: true, keyParameters);
        signer.BlockUpdate(message, 0, message.Length);
        return signer.GenerateSignature();
    }

    /// <summary>Verifies a pure FIPS 204 ML-DSA-65 signature against a message and 1952-byte public key.</summary>
    public static bool Verify(byte[] message, byte[] signature, byte[] publicKey)
    {
        ArgumentNullException.ThrowIfNull(message);
        ArgumentNullException.ThrowIfNull(signature);
        ArgumentNullException.ThrowIfNull(publicKey);
        if (publicKey.Length != PublicKeySize || signature.Length != SignatureSize)
        {
            return false;
        }

        try
        {
            var keyParameters = MLDsaPublicKeyParameters.FromEncoding(MLDsaParameters.ml_dsa_65, publicKey);
            var verifier = new MLDsaSigner(MLDsaParameters.ml_dsa_65, deterministic: false);
            verifier.Init(forSigning: false, keyParameters);
            verifier.BlockUpdate(message, 0, message.Length);
            return verifier.VerifySignature(signature);
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or CryptoException or IndexOutOfRangeException)
        {
            return false;
        }
    }

    private static MLDsaPrivateKeyParameters ParsePrivateKey(byte[] privateKey)
    {
        ArgumentNullException.ThrowIfNull(privateKey);
        if (privateKey.Length == PrivateKeySize)
        {
            return MLDsaPrivateKeyParameters.FromEncoding(MLDsaParameters.ml_dsa_65, privateKey);
        }

        if (privateKey.Length == SeedSize)
        {
            return MLDsaPrivateKeyParameters.FromSeed(MLDsaParameters.ml_dsa_65, privateKey);
        }

        throw new ArgumentException(
            $"ML-DSA-65 private keys must be {PrivateKeySize} bytes or a {SeedSize}-byte seed.",
            nameof(privateKey));
    }
}
