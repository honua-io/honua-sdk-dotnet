// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Text;
using Honua.Sdk.Field.Provenance;

namespace Honua.Sdk.Field.Tests.Provenance;

public sealed class CompositeProvenanceSigningTests
{
    [Fact]
    public void Sign_then_verify_round_trips_and_enforces_exact_wire_sizes()
    {
        var (priv, pub) = CompositeProvenanceSigning.GenerateKeyPair();
        var message = Encoding.UTF8.GetBytes("composite provenance payload");

        var signature = CompositeProvenanceSigning.Sign(message, priv);

        Assert.Equal(4064, priv.Length);
        Assert.Equal(1984, pub.Length);
        Assert.Equal(3373, signature.Length);
        Assert.Equal(CompositeProvenanceSigning.PublicKeySize, pub.Length);
        Assert.Equal(CompositeProvenanceSigning.SignatureSize, signature.Length);
        Assert.Equal(pub, CompositeProvenanceSigning.PublicKeyFromPrivate(priv));
        Assert.True(CompositeProvenanceSigning.IsValidPublicKey(pub));
        Assert.True(CompositeProvenanceSigning.Verify(message, signature, pub));
    }

    [Fact]
    public void Seed_encoded_composite_private_key_derives_public_key_and_verifies()
    {
        var (edPriv, edPub) = Ed25519Signing.GenerateKeyPair();
        var mlSeed = Enumerable.Range(10, MlDsa65Signing.SeedSize).Select(i => (byte)i).ToArray();
        var (_, mlPub) = MlDsa65Signing.GenerateKeyPairFromSeed(mlSeed);
        var compositePriv = CompositeProvenanceSigning.EncodePrivateKey(edPriv, mlSeed);
        var expectedPub = CompositeProvenanceSigning.EncodePublicKey(edPub, mlPub);
        var message = Encoding.UTF8.GetBytes("seed composite payload");

        Assert.Equal(CompositeProvenanceSigning.SeedPrivateKeySize, compositePriv.Length);
        Assert.Equal(expectedPub, CompositeProvenanceSigning.PublicKeyFromPrivate(compositePriv));

        var sig = CompositeProvenanceSigning.Sign(message, compositePriv);
        Assert.True(CompositeProvenanceSigning.Verify(message, sig, expectedPub));
    }

    [Fact]
    public void Verify_fails_when_only_ed25519_signature_component_is_tampered()
    {
        var (priv, pub) = CompositeProvenanceSigning.GenerateKeyPair();
        var message = Encoding.UTF8.GetBytes("dual-algorithm payload");
        var signature = CompositeProvenanceSigning.Sign(message, priv);
        var (edSig, mlSig) = CompositeProvenanceSigning.SplitSignature(signature);
        var (edPub, mlPub) = CompositeProvenanceSigning.SplitPublicKey(pub);

        var tamperedEdSig = (byte[])edSig.Clone();
        tamperedEdSig[0] ^= 0x01;
        var tamperedComposite = CompositeProvenanceSigning.EncodeSignature(tamperedEdSig, mlSig);

        Assert.False(CompositeProvenanceSigning.Verify(message, tamperedComposite, pub));
        // Confirm the ML-DSA-65 component itself is still intact over the domain-separated input.
        var domainInput = DomainInput(message);
        Assert.True(MlDsa65Signing.Verify(domainInput, mlSig, mlPub));
        Assert.False(Ed25519Signing.Verify(domainInput, tamperedEdSig, edPub));
    }

    [Fact]
    public void Verify_fails_when_only_ml_dsa_65_signature_component_is_tampered()
    {
        var (priv, pub) = CompositeProvenanceSigning.GenerateKeyPair();
        var message = Encoding.UTF8.GetBytes("dual-algorithm payload");
        var signature = CompositeProvenanceSigning.Sign(message, priv);
        var (edSig, mlSig) = CompositeProvenanceSigning.SplitSignature(signature);
        var (edPub, mlPub) = CompositeProvenanceSigning.SplitPublicKey(pub);

        var tamperedMlSig = (byte[])mlSig.Clone();
        tamperedMlSig[42] ^= 0x01;
        var tamperedComposite = CompositeProvenanceSigning.EncodeSignature(edSig, tamperedMlSig);

        Assert.False(CompositeProvenanceSigning.Verify(message, tamperedComposite, pub));
        // Confirm the Ed25519 component itself is still intact over the domain-separated input.
        var domainInput = DomainInput(message);
        Assert.True(Ed25519Signing.Verify(domainInput, edSig, edPub));
        Assert.False(MlDsa65Signing.Verify(domainInput, tamperedMlSig, mlPub));
    }

    [Fact]
    public void Domain_separation_prevents_stripping_or_cross_algorithm_stitching()
    {
        var (edPriv, edPub) = Ed25519Signing.GenerateKeyPair();
        var (mlPriv, mlPub) = MlDsa65Signing.GenerateKeyPair();
        var compositePriv = CompositeProvenanceSigning.EncodePrivateKey(edPriv, mlPriv);
        var compositePub = CompositeProvenanceSigning.EncodePublicKey(edPub, mlPub);
        var message = Encoding.UTF8.GetBytes("anti-downgrade payload");

        // Stripping either component from a composite signature must fail standalone verification.
        var compositeSig = CompositeProvenanceSigning.Sign(message, compositePriv);
        var (strippedEdSig, strippedMlSig) = CompositeProvenanceSigning.SplitSignature(compositeSig);
        Assert.False(Ed25519Signing.Verify(message, strippedEdSig, edPub));
        Assert.False(MlDsa65Signing.Verify(message, strippedMlSig, mlPub));

        // Stitching standalone signatures into a composite envelope must fail composite verification.
        var standaloneEdSig = Ed25519Signing.Sign(message, edPriv);
        var standaloneMlSig = MlDsa65Signing.Sign(message, mlPriv);
        var stitched = CompositeProvenanceSigning.EncodeSignature(standaloneEdSig, standaloneMlSig);
        Assert.False(CompositeProvenanceSigning.Verify(message, stitched, compositePub));
    }

    [Fact]
    public void Verify_fails_when_either_public_key_component_is_swapped_or_sized_wrong()
    {
        var (priv, pub) = CompositeProvenanceSigning.GenerateKeyPair();
        var (_, otherPub) = CompositeProvenanceSigning.GenerateKeyPair();
        var (edPub, mlPub) = CompositeProvenanceSigning.SplitPublicKey(pub);
        var (otherEdPub, otherMlPub) = CompositeProvenanceSigning.SplitPublicKey(otherPub);
        var message = Encoding.UTF8.GetBytes("swap test");
        var signature = CompositeProvenanceSigning.Sign(message, priv);

        Assert.False(CompositeProvenanceSigning.Verify(message, signature, CompositeProvenanceSigning.EncodePublicKey(otherEdPub, mlPub)));
        Assert.False(CompositeProvenanceSigning.Verify(message, signature, CompositeProvenanceSigning.EncodePublicKey(edPub, otherMlPub)));
        Assert.False(CompositeProvenanceSigning.Verify(message, signature, edPub));
        Assert.False(CompositeProvenanceSigning.Verify(message, signature, mlPub));
        Assert.False(CompositeProvenanceSigning.Verify(message, new byte[64], pub));
        Assert.False(CompositeProvenanceSigning.Verify(message, new byte[MlDsa65Signing.SignatureSize], pub));
        Assert.False(CompositeProvenanceSigning.IsValidPublicKey(null));
        Assert.False(CompositeProvenanceSigning.IsValidPublicKey(edPub));
    }

    [Fact]
    public void Encoding_and_splitting_helpers_guard_invalid_lengths()
    {
        Assert.Throws<ArgumentException>(() => CompositeProvenanceSigning.EncodePublicKey(new byte[31], new byte[MlDsa65Signing.PublicKeySize]));
        Assert.Throws<ArgumentException>(() => CompositeProvenanceSigning.EncodePublicKey(new byte[32], new byte[32]));
        Assert.Throws<ArgumentException>(() => CompositeProvenanceSigning.SplitPublicKey(new byte[1952]));
        Assert.Throws<ArgumentException>(() => CompositeProvenanceSigning.EncodePrivateKey(new byte[16], new byte[MlDsa65Signing.SeedSize]));
        Assert.Throws<ArgumentException>(() => CompositeProvenanceSigning.EncodePrivateKey(new byte[32], new byte[100]));
        Assert.Throws<ArgumentException>(() => CompositeProvenanceSigning.SplitPrivateKey(new byte[4032]));
        Assert.Throws<ArgumentException>(() => CompositeProvenanceSigning.EncodeSignature(new byte[63], new byte[MlDsa65Signing.SignatureSize]));
        Assert.Throws<ArgumentException>(() => CompositeProvenanceSigning.EncodeSignature(new byte[64], new byte[64]));
        Assert.Throws<ArgumentException>(() => CompositeProvenanceSigning.SplitSignature(new byte[3309]));
    }

    private static byte[] DomainInput(byte[] message)
    {
        var prefix = Encoding.UTF8.GetBytes(CompositeProvenanceSigning.DomainSeparator + "\0");
        var combined = new byte[prefix.Length + message.Length];
        Buffer.BlockCopy(prefix, 0, combined, 0, prefix.Length);
        Buffer.BlockCopy(message, 0, combined, prefix.Length, message.Length);
        return combined;
    }
}
