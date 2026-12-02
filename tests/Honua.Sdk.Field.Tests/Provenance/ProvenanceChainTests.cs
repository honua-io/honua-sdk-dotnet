// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Text;
using Honua.Sdk.Field.Provenance;

namespace Honua.Sdk.Field.Tests.Provenance;

public sealed class ProvenanceChainTests
{
    private static readonly DateTimeOffset CapturedAt = new(2026, 6, 14, 9, 30, 0, TimeSpan.Zero);
    private static readonly byte[] Photo = Encoding.UTF8.GetBytes("...original JPEG bytes...");
    private static readonly byte[] Redacted = Encoding.UTF8.GetBytes("...redacted JPEG bytes...");

    private static ProvenanceChain CaptureOnly(byte[] priv) => ProvenanceChainBuilder.StartCapture(
        new CaptureProvenance
        {
            ContentSha256 = ContentHash.Sha256Hex(Photo),
            CapturedAtUtc = CapturedAt,
            CapturingUserId = "field-user-7",
            DeviceId = "device-abc",
            Latitude = 48.1173,
            Longitude = 11.51667,
            AccuracyMeters = 0.03,
        },
        priv);

    private static ProvenanceEditStep EditStep(byte[] content, int minutesAfter, string? note = null) => new()
    {
        NewContentSha256 = ContentHash.Sha256Hex(content),
        EditedAtUtc = CapturedAt.AddMinutes(minutesAfter),
        ActorId = "field-user-7",
        DeviceId = "device-abc",
        Note = note,
    };

    private static ProvenanceSyncStep SyncStep(int minutesAfter) => new()
    {
        SyncedAtUtc = CapturedAt.AddMinutes(minutesAfter),
        ActorId = "sync-service",
        DeviceId = "device-abc",
    };

    [Fact]
    public void Capture_edit_sync_chain_links_and_verifies()
    {
        var (capPriv, _) = Ed25519Signing.GenerateKeyPair();
        var (editPriv, _) = Ed25519Signing.GenerateKeyPair();
        var (syncPriv, _) = Ed25519Signing.GenerateKeyPair();

        var chain = CaptureOnly(capPriv);
        chain = ProvenanceChainBuilder.AppendEdit(chain, EditStep(Redacted, 5, "blurred faces"), editPriv);
        chain = ProvenanceChainBuilder.AppendSync(chain, SyncStep(20), syncPriv);

        Assert.Equal(3, chain.Assertions.Count);
        Assert.Equal(chain.Assertions[0].Assertion.LinkHash(), chain.Assertions[1].Assertion.PriorAssertionSha256);
        Assert.Equal(chain.Assertions[1].Assertion.LinkHash(), chain.Assertions[2].Assertion.PriorAssertionSha256);
        Assert.True(ProvenanceChainVerifier.VerifyChain(chain).IsValid);
        Assert.Equal(ProvenanceChainStatus.Valid, ProvenanceChainVerifier.Verify(chain, Redacted).Status);
        Assert.Equal(ProvenanceAction.Sync, chain.Head!.Assertion.Action);
    }

    [Fact]
    public void Swapped_head_media_is_content_mismatch_even_with_intact_chain()
    {
        var (priv, _) = Ed25519Signing.GenerateKeyPair();
        var chain = CaptureOnly(priv);

        var result = ProvenanceChainVerifier.Verify(chain, Encoding.UTF8.GetBytes("...edited bytes..."));

        Assert.Equal(ProvenanceChainStatus.ContentMismatch, result.Status);
        Assert.Equal(0, result.BreakIndex);
        Assert.True(ProvenanceChainVerifier.VerifyChain(chain).IsValid);
    }

    [Fact]
    public void Tampering_with_middle_assertion_breaks_its_signature()
    {
        var (capPriv, _) = Ed25519Signing.GenerateKeyPair();
        var (editPriv, _) = Ed25519Signing.GenerateKeyPair();

        var chain = ProvenanceChainBuilder.AppendEdit(CaptureOnly(capPriv), EditStep(Redacted, 5), editPriv);
        var tampered = chain.Assertions[1] with
        {
            Assertion = chain.Assertions[1].Assertion with { Latitude = 51.5, Longitude = -0.12 },
        };
        var broken = new ProvenanceChain([chain.Assertions[0], tampered]);

        var result = ProvenanceChainVerifier.VerifyChain(broken);
        Assert.Equal(ProvenanceChainStatus.SignatureInvalid, result.Status);
        Assert.Equal(1, result.BreakIndex);
    }

    [Fact]
    public void Removing_a_link_reports_sequence_broken()
    {
        var (capPriv, _) = Ed25519Signing.GenerateKeyPair();
        var (editPriv, _) = Ed25519Signing.GenerateKeyPair();
        var (syncPriv, _) = Ed25519Signing.GenerateKeyPair();

        var chain = CaptureOnly(capPriv);
        chain = ProvenanceChainBuilder.AppendEdit(chain, EditStep(Redacted, 5), editPriv);
        chain = ProvenanceChainBuilder.AppendSync(chain, SyncStep(20), syncPriv);
        var spliced = new ProvenanceChain([chain.Assertions[0], chain.Assertions[2]]);

        var result = ProvenanceChainVerifier.VerifyChain(spliced);
        Assert.Equal(ProvenanceChainStatus.SequenceBroken, result.Status);
        Assert.Equal(1, result.BreakIndex);
    }

    [Fact]
    public void Reparenting_a_link_to_forged_prior_hash_reports_link_broken()
    {
        var (capPriv, _) = Ed25519Signing.GenerateKeyPair();
        var (editPriv, editPub) = Ed25519Signing.GenerateKeyPair();

        var chain = ProvenanceChainBuilder.AppendEdit(CaptureOnly(capPriv), EditStep(Redacted, 5), editPriv);
        var forgedAssertion = chain.Assertions[1].Assertion with { PriorAssertionSha256 = new string('0', 64) };
        var forgedSig = Convert.ToBase64String(Ed25519Signing.Sign(forgedAssertion.ToCanonicalBytes(), editPriv));
        var forgedLink = new SignedProvenanceAssertion(forgedAssertion, forgedSig, Convert.ToBase64String(editPub));

        var result = ProvenanceChainVerifier.VerifyChain(new ProvenanceChain([chain.Assertions[0], forgedLink]));
        Assert.Equal(ProvenanceChainStatus.LinkBroken, result.Status);
        Assert.Equal(1, result.BreakIndex);
    }

    [Fact]
    public void Non_capture_genesis_and_malformed_signature_are_reported()
    {
        var (priv, _) = Ed25519Signing.GenerateKeyPair();
        var chain = CaptureOnly(priv);

        var badGenesis = new ProvenanceChain([chain.Assertions[0] with { Assertion = chain.Assertions[0].Assertion with { Action = ProvenanceAction.Edit } }]);
        var genesisResult = ProvenanceChainVerifier.VerifyChain(badGenesis);
        Assert.Equal(ProvenanceChainStatus.GenesisInvalid, genesisResult.Status);
        Assert.Equal(0, genesisResult.BreakIndex);

        var malformed = new ProvenanceChain([chain.Assertions[0] with { SignatureBase64 = "not-base64-!!" }]);
        var malformedResult = ProvenanceChainVerifier.VerifyChain(malformed);
        Assert.Equal(ProvenanceChainStatus.Malformed, malformedResult.Status);
        Assert.Equal(0, malformedResult.BreakIndex);
    }

    [Fact]
    public void Reforged_chain_passes_internal_checks_but_is_rejected_when_anchored()
    {
        var (attackerPriv, _) = Ed25519Signing.GenerateKeyPair();
        var (_, registeredDevicePub) = Ed25519Signing.GenerateKeyPair();
        var forged = CaptureOnly(attackerPriv);

        Assert.True(ProvenanceChainVerifier.VerifyChain(forged).IsValid);

        var trust = new ProvenanceTrustOptions([registeredDevicePub]);
        var anchored = ProvenanceChainVerifier.VerifyChain(forged, trust);
        Assert.Equal(ProvenanceChainStatus.UntrustedSigner, anchored.Status);
        Assert.Equal(0, anchored.BreakIndex);

        var anchoredWithContent = ProvenanceChainVerifier.Verify(forged, Photo, trust);
        Assert.Equal(ProvenanceChainStatus.UntrustedSigner, anchoredWithContent.Status);
    }

    [Fact]
    public void Trust_policy_controls_whether_non_genesis_steps_must_be_registered()
    {
        var (capPriv, capPub) = Ed25519Signing.GenerateKeyPair();
        var (editPriv, editPub) = Ed25519Signing.GenerateKeyPair();

        var chain = ProvenanceChainBuilder.AppendEdit(CaptureOnly(capPriv), EditStep(Redacted, 5, "blurred faces"), editPriv);

        var genesisTrust = new ProvenanceTrustOptions([capPub]);
        Assert.True(ProvenanceChainVerifier.VerifyChain(chain, genesisTrust).IsValid);
        Assert.Equal(ProvenanceChainStatus.Valid, ProvenanceChainVerifier.Verify(chain, Redacted, genesisTrust).Status);

        var strict = ProvenanceChainVerifier.VerifyChain(
            chain,
            new ProvenanceTrustOptions([capPub], ProvenanceTrustPolicy.EveryStep));
        Assert.Equal(ProvenanceChainStatus.UntrustedSigner, strict.Status);
        Assert.Equal(1, strict.BreakIndex);

        Assert.True(ProvenanceChainVerifier.VerifyChain(
            chain,
            new ProvenanceTrustOptions([capPub, editPub], ProvenanceTrustPolicy.EveryStep)).IsValid);
    }

    [Fact]
    public void Guards_empty_chains_and_invalid_arguments()
    {
        var (priv, _) = Ed25519Signing.GenerateKeyPair();
        var chain = CaptureOnly(priv);

        Assert.Equal(ProvenanceChainStatus.Empty, ProvenanceChainVerifier.VerifyChain(new ProvenanceChain([])).Status);
        Assert.Equal(ProvenanceChainStatus.Empty, ProvenanceChainVerifier.VerifyChain(null).Status);
        Assert.Throws<ArgumentException>(() => ProvenanceChainVerifier.VerifyChain(chain, new ProvenanceTrustOptions([])));
        Assert.Throws<ArgumentNullException>(() => ProvenanceChainVerifier.VerifyChain(chain, null!));
        Assert.Throws<ArgumentException>(() => ProvenanceChainVerifier.Verify(chain, Photo, new ProvenanceTrustOptions([])));
        Assert.Throws<InvalidOperationException>(() => ProvenanceChainBuilder.AppendSync(new ProvenanceChain([]), SyncStep(1), priv));
        Assert.Throws<ArgumentNullException>(() => ProvenanceChainVerifier.Verify(chain, null!));
    }
}
