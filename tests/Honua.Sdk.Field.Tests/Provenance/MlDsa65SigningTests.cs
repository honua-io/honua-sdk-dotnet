// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Security.Cryptography;
using System.Text;
using Honua.Sdk.Field.Provenance;
using Org.BouncyCastle.Crypto.Parameters;
using Org.BouncyCastle.Crypto.Signers;

namespace Honua.Sdk.Field.Tests.Provenance;

public sealed class MlDsa65SigningTests
{
    [Fact]
    public void Sign_then_verify_round_trips_with_generated_key_pair()
    {
        var (priv, pub) = MlDsa65Signing.GenerateKeyPair();
        var message = Encoding.UTF8.GetBytes("the quick brown fox");

        var signature = MlDsa65Signing.Sign(message, priv);

        Assert.Equal(MlDsa65Signing.PrivateKeySize, priv.Length);
        Assert.Equal(MlDsa65Signing.PublicKeySize, pub.Length);
        Assert.Equal(MlDsa65Signing.SignatureSize, signature.Length);
        Assert.True(MlDsa65Signing.IsValidPublicKey(pub));
        Assert.True(MlDsa65Signing.Verify(message, signature, pub));
    }

    [Fact]
    public void Seed_key_pair_derivation_and_signing_round_trip()
    {
        var seed = Enumerable.Range(0, MlDsa65Signing.SeedSize).Select(i => (byte)i).ToArray();
        var (priv, pub) = MlDsa65Signing.GenerateKeyPairFromSeed(seed);
        var (privAgain, pubAgain) = MlDsa65Signing.GenerateKeyPairFromSeed(seed);
        var message = Encoding.UTF8.GetBytes("seed-derived provenance");

        Assert.Equal(priv, privAgain);
        Assert.Equal(pub, pubAgain);
        Assert.Equal(pub, MlDsa65Signing.PublicKeyFromPrivate(priv));
        Assert.Equal(pub, MlDsa65Signing.PublicKeyFromPrivate(seed));

        var sigFromSeed = MlDsa65Signing.Sign(message, seed);
        var sigFromExpanded = MlDsa65Signing.Sign(message, priv);
        Assert.True(MlDsa65Signing.Verify(message, sigFromSeed, pub));
        Assert.True(MlDsa65Signing.Verify(message, sigFromExpanded, pub));
    }

    private const string InteropVectorMessage = "honua-fips204-mldsa65-interop-v1";

    private const string InteropVectorPublicKeyBase64 =
        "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";

    private const string InteropVectorSignatureBase64 =
        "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";

    [Fact]
    public void Cross_implementation_fips_204_pure_ml_dsa_65_vector_verifies_and_rejects_tamper()
    {
        var message = Encoding.UTF8.GetBytes(InteropVectorMessage);
        var publicKey = Convert.FromBase64String(InteropVectorPublicKeyBase64);
        var signature = Convert.FromBase64String(InteropVectorSignatureBase64);

        Assert.Equal(MlDsa65Signing.PublicKeySize, publicKey.Length);
        Assert.Equal(MlDsa65Signing.SignatureSize, signature.Length);
        Assert.True(MlDsa65Signing.IsValidPublicKey(publicKey));
        Assert.True(MlDsa65Signing.Verify(message, signature, publicKey));

        var flippedSig = (byte[])signature.Clone();
        flippedSig[0] ^= 0x01;
        Assert.False(MlDsa65Signing.Verify(message, flippedSig, publicKey));

        var flippedPub = (byte[])publicKey.Clone();
        flippedPub[100] ^= 0x01;
        Assert.False(MlDsa65Signing.Verify(message, signature, flippedPub));
        Assert.False(MlDsa65Signing.Verify(Encoding.UTF8.GetBytes(InteropVectorMessage + "!"), signature, publicKey));
    }

    [Fact]
    public void Deterministic_fips_204_signing_is_reproducible_and_verifies()
    {
        var seed = Enumerable.Range(0, MlDsa65Signing.SeedSize).Select(i => (byte)i).ToArray();
        var message = Encoding.UTF8.GetBytes("Honua FIPS 204 ML-DSA-65 capture provenance vector");
        var keyParams = MLDsaPrivateKeyParameters.FromSeed(MLDsaParameters.ml_dsa_65, seed);
        var expectedPub = keyParams.GetPublicKey().GetEncoded();

        var firstSig = SignDeterministic(keyParams, message);
        var secondSig = SignDeterministic(MLDsaPrivateKeyParameters.FromSeed(MLDsaParameters.ml_dsa_65, seed), message);

        Assert.Equal(expectedPub, MlDsa65Signing.PublicKeyFromPrivate(seed));
        Assert.Equal(SHA256.HashData(firstSig), SHA256.HashData(secondSig));
        Assert.True(MlDsa65Signing.Verify(message, firstSig, expectedPub));

        var flippedEndSig = (byte[])firstSig.Clone();
        flippedEndSig[^1] ^= 0x80;
        Assert.False(MlDsa65Signing.Verify(message, flippedEndSig, expectedPub));
    }

    private static byte[] SignDeterministic(MLDsaPrivateKeyParameters keyParams, byte[] message)
    {
        var signer = new MLDsaSigner(MLDsaParameters.ml_dsa_65, deterministic: true);
        signer.Init(forSigning: true, keyParams);
        signer.BlockUpdate(message, 0, message.Length);
        return signer.GenerateSignature();
    }

    [Fact]
    public void Verify_fails_for_modified_message_and_different_key()
    {
        var (priv, pub) = MlDsa65Signing.GenerateKeyPair();
        var (_, otherPub) = MlDsa65Signing.GenerateKeyPair();
        var message = Encoding.UTF8.GetBytes("original");
        var signature = MlDsa65Signing.Sign(message, priv);

        Assert.False(MlDsa65Signing.Verify(Encoding.UTF8.GetBytes("modified"), signature, pub));
        Assert.False(MlDsa65Signing.Verify(message, signature, otherPub));
    }

    [Fact]
    public void Verify_returns_false_without_throwing_for_wrong_lengths_and_malformed_bytes()
    {
        var (priv, pub) = MlDsa65Signing.GenerateKeyPair();
        var message = Encoding.UTF8.GetBytes("data");
        var signature = MlDsa65Signing.Sign(message, priv);

        Assert.False(MlDsa65Signing.Verify(message, signature, []));
        Assert.False(MlDsa65Signing.Verify(message, signature, new byte[Ed25519Signing.KeySize]));
        Assert.False(MlDsa65Signing.Verify(message, signature, new byte[MlDsa65Signing.PublicKeySize - 1]));
        Assert.False(MlDsa65Signing.Verify(message, signature, new byte[MlDsa65Signing.PublicKeySize + 1]));
        Assert.False(MlDsa65Signing.Verify(message, [], pub));
        Assert.False(MlDsa65Signing.Verify(message, new byte[Ed25519Signing.SignatureSize], pub));
        Assert.False(MlDsa65Signing.Verify(message, new byte[MlDsa65Signing.SignatureSize - 1], pub));
        Assert.False(MlDsa65Signing.Verify(message, new byte[MlDsa65Signing.SignatureSize + 1], pub));

        var allOnesSig = Enumerable.Repeat((byte)0xFF, MlDsa65Signing.SignatureSize).ToArray();
        var allOnesPub = Enumerable.Repeat((byte)0xFF, MlDsa65Signing.PublicKeySize).ToArray();
        Assert.False(MlDsa65Signing.Verify(message, allOnesSig, pub));
        Assert.False(MlDsa65Signing.Verify(message, signature, allOnesPub));
        Assert.False(MlDsa65Signing.Verify(message, new byte[MlDsa65Signing.SignatureSize], new byte[MlDsa65Signing.PublicKeySize]));
        Assert.False(MlDsa65Signing.IsValidPublicKey(null));
        Assert.False(MlDsa65Signing.IsValidPublicKey(new byte[32]));
    }

    [Fact]
    public void Methods_guard_null_and_wrong_length_private_keys_and_seeds()
    {
        var (priv, pub) = MlDsa65Signing.GenerateKeyPair();
        Assert.Throws<ArgumentNullException>(() => MlDsa65Signing.Sign(null!, priv));
        Assert.Throws<ArgumentNullException>(() => MlDsa65Signing.Sign([1], null!));
        Assert.Throws<ArgumentNullException>(() => MlDsa65Signing.Verify(null!, [1], pub));
        Assert.Throws<ArgumentNullException>(() => MlDsa65Signing.Verify([1], null!, pub));
        Assert.Throws<ArgumentNullException>(() => MlDsa65Signing.Verify([1], [1], null!));
        Assert.Throws<ArgumentNullException>(() => MlDsa65Signing.PublicKeyFromPrivate(null!));
        Assert.Throws<ArgumentNullException>(() => MlDsa65Signing.GenerateKeyPairFromSeed(null!));
        Assert.Throws<ArgumentException>(() => MlDsa65Signing.GenerateKeyPairFromSeed(new byte[31]));
        Assert.Throws<ArgumentException>(() => MlDsa65Signing.PublicKeyFromPrivate(new byte[64]));
        Assert.Throws<ArgumentException>(() => MlDsa65Signing.Sign([1], new byte[100]));
    }
}
