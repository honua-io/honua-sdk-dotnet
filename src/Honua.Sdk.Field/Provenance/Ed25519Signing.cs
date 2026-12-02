// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Org.BouncyCastle.Crypto;
using Org.BouncyCastle.Crypto.Generators;
using Org.BouncyCastle.Crypto.Parameters;
using Org.BouncyCastle.Crypto.Signers;
using Org.BouncyCastle.Security;

namespace Honua.Sdk.Field.Provenance;

/// <summary>Managed Ed25519 key generation, signing, and verification primitives for capture provenance.</summary>
public static class Ed25519Signing
{
    /// <summary>Fixed byte length of a raw Ed25519 public or private key.</summary>
    public const int KeySize = 32;

    /// <summary>Fixed byte length of an Ed25519 signature.</summary>
    public const int SignatureSize = 64;

    /// <summary>Generates a fresh raw 32-byte Ed25519 private and public key pair.</summary>
    public static (byte[] PrivateKey, byte[] PublicKey) GenerateKeyPair()
    {
        var generator = new Ed25519KeyPairGenerator();
        generator.Init(new Ed25519KeyGenerationParameters(new SecureRandom()));
        var pair = generator.GenerateKeyPair();
        var priv = (Ed25519PrivateKeyParameters)pair.Private;
        var pub = (Ed25519PublicKeyParameters)pair.Public;
        return (priv.GetEncoded(), pub.GetEncoded());
    }

    /// <summary>Derives the raw 32-byte public key corresponding to a raw private key.</summary>
    public static byte[] PublicKeyFromPrivate(byte[] privateKey)
    {
        RequirePrivateKey(privateKey);
        return new Ed25519PrivateKeyParameters(privateKey, 0).GeneratePublicKey().GetEncoded();
    }

    /// <summary>Signs a message buffer with a raw 32-byte Ed25519 private key.</summary>
    public static byte[] Sign(byte[] message, byte[] privateKey)
    {
        ArgumentNullException.ThrowIfNull(message);
        RequirePrivateKey(privateKey);
        var signer = new Ed25519Signer();
        signer.Init(forSigning: true, new Ed25519PrivateKeyParameters(privateKey, 0));
        signer.BlockUpdate(message, 0, message.Length);
        return signer.GenerateSignature();
    }

    private static void RequirePrivateKey(byte[] privateKey)
    {
        ArgumentNullException.ThrowIfNull(privateKey);
        if (privateKey.Length != KeySize)
        {
            throw new ArgumentException($"Ed25519 private keys must be exactly {KeySize} bytes.", nameof(privateKey));
        }
    }

    /// <summary>Verifies an Ed25519 signature against a message and raw 32-byte public key.</summary>
    public static bool Verify(byte[] message, byte[] signature, byte[] publicKey)
    {
        ArgumentNullException.ThrowIfNull(message);
        ArgumentNullException.ThrowIfNull(signature);
        ArgumentNullException.ThrowIfNull(publicKey);
        if (publicKey.Length != KeySize || signature.Length != SignatureSize)
        {
            return false;
        }

        try
        {
            var verifier = new Ed25519Signer();
            verifier.Init(forSigning: false, new Ed25519PublicKeyParameters(publicKey, 0));
            verifier.BlockUpdate(message, 0, message.Length);
            return verifier.VerifySignature(signature);
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or CryptoException)
        {
            return false;
        }
    }
}
