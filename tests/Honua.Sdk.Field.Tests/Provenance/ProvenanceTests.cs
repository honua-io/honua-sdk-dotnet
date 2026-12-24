// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Text;
using Honua.Sdk.Field.Provenance;

namespace Honua.Sdk.Field.Tests.Provenance;

public sealed class ProvenanceTests
{
    private static readonly DateTimeOffset CapturedAt = new(2026, 6, 14, 9, 30, 0, TimeSpan.Zero);
    private static readonly byte[] Photo = Encoding.UTF8.GetBytes("...pretend JPEG bytes...");

    private static CaptureProvenance SampleManifest(byte[]? content = null) => new()
    {
        ContentSha256 = ContentHash.Sha256Hex(content ?? Photo),
        CapturedAtUtc = CapturedAt,
        CapturingUserId = "field-user-7",
        DeviceId = "device-abc",
        Latitude = 48.1173,
        Longitude = 11.51667,
        AccuracyMeters = 0.03,
    };

    private static SignedProvenance SignSample(byte[] priv, byte[]? content = null)
        => ProvenanceSigner.Sign(SampleManifest(content), priv);

    [Fact]
    public void Sha256Hex_is_lowercase_64_chars_and_stable()
    {
        var hash = ContentHash.Sha256Hex(Photo);

        Assert.Equal(64, hash.Length);
        Assert.All(hash, c => Assert.True(char.IsDigit(c) || c is >= 'a' and <= 'f'));
        Assert.Equal(hash, ContentHash.Sha256Hex(Photo));
        Assert.True(ContentHash.Matches(Photo, hash));
        Assert.False(ContentHash.Matches(Encoding.UTF8.GetBytes("tampered"), hash));
    }

    [Fact]
    public void Canonical_bytes_are_deterministic_and_sensitive_to_every_field()
    {
        var baseManifest = SampleManifest();

        Assert.Equal(baseManifest.ToCanonicalBytes(), baseManifest.ToCanonicalBytes());
        Assert.NotEqual(baseManifest.ToCanonicalBytes(), (baseManifest with { DeviceId = "other" }).ToCanonicalBytes());
        Assert.NotEqual(baseManifest.ToCanonicalBytes(), (baseManifest with { Latitude = 0 }).ToCanonicalBytes());
        Assert.NotEqual(baseManifest.ToCanonicalBytes(), (baseManifest with { Latitude = null }).ToCanonicalBytes());
    }

    [Fact]
    public void Signed_provenance_verifies_against_the_signing_key()
    {
        var (priv, pub) = Ed25519Signing.GenerateKeyPair();
        var signed = SignSample(priv);

        Assert.True(ProvenanceVerifier.VerifySignature(signed, pub).IsValid);
        Assert.Equal(ProvenanceStatus.Valid, ProvenanceVerifier.Verify(signed, Photo, pub).Status);
    }

    [Fact]
    public void A_different_key_does_not_verify()
    {
        var (priv, _) = Ed25519Signing.GenerateKeyPair();
        var (_, otherPub) = Ed25519Signing.GenerateKeyPair();
        var signed = SignSample(priv);

        Assert.Equal(ProvenanceStatus.SignatureInvalid, ProvenanceVerifier.VerifySignature(signed, otherPub).Status);
    }

    [Fact]
    public void Tampered_metadata_breaks_the_signature()
    {
        var (priv, pub) = Ed25519Signing.GenerateKeyPair();
        var signed = SignSample(priv);
        var relocated = signed with { Manifest = signed.Manifest with { Latitude = 51.5, Longitude = -0.12 } };

        Assert.Equal(ProvenanceStatus.SignatureInvalid, ProvenanceVerifier.VerifySignature(relocated, pub).Status);
    }

    [Fact]
    public void Altered_media_is_detected_as_content_mismatch_even_with_valid_signature()
    {
        var (priv, pub) = Ed25519Signing.GenerateKeyPair();
        var signed = SignSample(priv);
        var edited = Encoding.UTF8.GetBytes("...edited JPEG bytes...");

        var result = ProvenanceVerifier.Verify(signed, edited, pub);

        Assert.Equal(ProvenanceStatus.ContentMismatch, result.Status);
        Assert.False(result.IsValid);
        Assert.True(ProvenanceVerifier.VerifySignature(signed, pub).IsValid);
    }

    [Theory]
    [InlineData("not-base64-!!")]
    [InlineData("")]
    public void Malformed_signature_is_reported(string signature)
    {
        var (priv, pub) = Ed25519Signing.GenerateKeyPair();
        var signed = SignSample(priv) with { SignatureBase64 = signature };

        Assert.Equal(ProvenanceStatus.Malformed, ProvenanceVerifier.VerifySignature(signed, pub).Status);
    }

    [Fact]
    public void Verifier_and_signer_guard_null_and_blank_arguments()
    {
        var (priv, pub) = Ed25519Signing.GenerateKeyPair();
        Assert.Throws<ArgumentNullException>(() => ProvenanceVerifier.VerifySignature(SignSample(priv), null!));
        Assert.Throws<ArgumentNullException>(() => ProvenanceVerifier.Verify(null, null!, pub));
        Assert.Throws<ArgumentException>(() => ProvenanceSigner.Sign(SampleManifest() with { CapturingUserId = "" }, priv));
    }

    [Fact]
    public void Identifiers_of_more_than_one_line_are_refused()
    {
        var (priv, pub) = Ed25519Signing.GenerateKeyPair();
        var first = SampleManifest() with { DeviceId = "north\ncrew" };
        var second = SampleManifest() with { CapturingUserId = "north\r\ncrew" };
        var signed = SignSample(priv);
        var chain = ProvenanceChainBuilder.StartCapture(SampleManifest(), priv);
        var link = chain.Assertions[0];

        Assert.Throws<ArgumentException>(() => ProvenanceSigner.Sign(first, priv));
        Assert.Throws<ArgumentException>(() => ProvenanceChainBuilder.StartCapture(second, priv));
        Assert.Equal(ProvenanceStatus.Malformed, ProvenanceVerifier.VerifySignature(signed with { Manifest = second }, pub).Status);
        Assert.Equal(
            ProvenanceChainStatus.Malformed,
            ProvenanceChainVerifier.VerifyChain(new ProvenanceChain([link with { Assertion = link.Assertion with { ActorId = "north\ncrew" } }])).Status);
    }

    [Fact]
    public void Text_that_is_not_valid_unicode_is_refused()
    {
        var (priv, _) = Ed25519Signing.GenerateKeyPair();

        Assert.ThrowsAny<ArgumentException>(() => ProvenanceSigner.Sign(SampleManifest() with { DeviceId = "tablet-\ud800" }, priv));
    }
}
