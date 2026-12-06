// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Honua.Sdk.Field.Provenance;

namespace Honua.Sdk.Field.Tests.Provenance;

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(SignedProvenance))]
[JsonSerializable(typeof(ProvenanceChain))]
internal sealed partial class ProvenanceTestJsonContext : JsonSerializerContext;

public sealed class PqcProvenanceIntegrationTests
{
    private static readonly DateTimeOffset CapturedAt = new(2026, 6, 14, 9, 30, 0, TimeSpan.Zero);
    private static readonly byte[] Photo = Encoding.UTF8.GetBytes("...original field photo bytes...");
    private static readonly byte[] Redacted = Encoding.UTF8.GetBytes("...redacted field photo bytes...");

    private static CaptureProvenance SampleManifest(byte[]? content = null) => new()
    {
        ContentSha256 = ContentHash.Sha256Hex(content ?? Photo),
        CapturedAtUtc = CapturedAt,
        CapturingUserId = "field-user-42",
        DeviceId = "device-pqc-1",
        Latitude = 48.1173,
        Longitude = 11.51667,
        AccuracyMeters = 0.05,
    };

    private static ProvenanceEditStep EditStep(byte[] content, int minutesAfter) => new()
    {
        NewContentSha256 = ContentHash.Sha256Hex(content),
        EditedAtUtc = CapturedAt.AddMinutes(minutesAfter),
        ActorId = "field-user-42",
        DeviceId = "device-pqc-1",
        Note = "redacted plate",
    };

    private static ProvenanceSyncStep SyncStep(int minutesAfter) => new()
    {
        SyncedAtUtc = CapturedAt.AddMinutes(minutesAfter),
        ActorId = "sync-worker",
        DeviceId = "device-pqc-1",
    };

    [Theory]
    [InlineData(ProvenanceSignatureAlgorithm.Ed25519, "ed25519")]
    [InlineData(ProvenanceSignatureAlgorithm.MlDsa65, "ml-dsa-65")]
    [InlineData(ProvenanceSignatureAlgorithm.CompositeEd25519MlDsa65, "ed25519+ml-dsa-65")]
    public void Algorithm_wire_ids_round_trip_case_insensitively(
        ProvenanceSignatureAlgorithm algorithm,
        string expectedWireId)
    {
        Assert.Equal(expectedWireId, algorithm.ToWireId());
        Assert.True(ProvenanceSignatureAlgorithms.TryParseWireId(expectedWireId, out var parsed));
        Assert.Equal(algorithm, parsed);
        Assert.True(ProvenanceSignatureAlgorithms.TryParseWireId(expectedWireId.ToUpperInvariant(), out var parsedUpper));
        Assert.Equal(algorithm, parsedUpper);
        Assert.Equal(algorithm, ProvenanceSignatureAlgorithms.ParseWireId(expectedWireId));
    }

    [Fact]
    public void Algorithm_classification_and_wire_sizes_match_specification()
    {
        Assert.False(ProvenanceSignatureAlgorithm.Ed25519.IsPostQuantum());
        Assert.False(ProvenanceSignatureAlgorithm.Ed25519.IsHybrid());
        Assert.Equal(32, ProvenanceSignatureAlgorithm.Ed25519.GetPublicKeySize());
        Assert.Equal(64, ProvenanceSignatureAlgorithm.Ed25519.GetSignatureSize());

        Assert.True(ProvenanceSignatureAlgorithm.MlDsa65.IsPostQuantum());
        Assert.False(ProvenanceSignatureAlgorithm.MlDsa65.IsHybrid());
        Assert.Equal(1952, ProvenanceSignatureAlgorithm.MlDsa65.GetPublicKeySize());
        Assert.Equal(3309, ProvenanceSignatureAlgorithm.MlDsa65.GetSignatureSize());

        Assert.True(ProvenanceSignatureAlgorithm.CompositeEd25519MlDsa65.IsPostQuantum());
        Assert.True(ProvenanceSignatureAlgorithm.CompositeEd25519MlDsa65.IsHybrid());
        Assert.Equal(1984, ProvenanceSignatureAlgorithm.CompositeEd25519MlDsa65.GetPublicKeySize());
        Assert.Equal(3373, ProvenanceSignatureAlgorithm.CompositeEd25519MlDsa65.GetSignatureSize());
    }

    [Fact]
    public void Unknown_wire_ids_and_algorithms_fail_closed()
    {
        Assert.False(ProvenanceSignatureAlgorithms.TryParseWireId(null, out _));
        Assert.False(ProvenanceSignatureAlgorithms.TryParseWireId("", out _));
        Assert.False(ProvenanceSignatureAlgorithms.TryParseWireId("rsa-2048", out _));
        Assert.False(ProvenanceSignatureAlgorithms.TryParseWireId(" ml-dsa-65 ", out _));
        Assert.Throws<ArgumentException>(() => ProvenanceSignatureAlgorithms.ParseWireId("rsa-2048"));
        Assert.False(((ProvenanceSignatureAlgorithm)99).IsPostQuantum());
        Assert.Throws<ArgumentOutOfRangeException>(() => ((ProvenanceSignatureAlgorithm)99).ToWireId());
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<ProvenanceSignatureAlgorithm>("\"rsa\""));
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<ProvenanceSignatureAlgorithm>("99"));
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<ProvenanceSignatureAlgorithm>("true"));
    }

    [Fact]
    public void Legacy_json_without_algorithm_field_deserializes_as_ed25519_and_verifies()
    {
        var (priv, pub) = Ed25519Signing.GenerateKeyPair();
        var signed = ProvenanceSigner.Sign(SampleManifest(), priv);
        var webOptions = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        var legacyJson = JsonSerializer.Serialize(new { manifest = signed.Manifest, signatureBase64 = signed.SignatureBase64 }, webOptions);

        var deserialized = JsonSerializer.Deserialize(legacyJson, ProvenanceTestJsonContext.Default.SignedProvenance);

        Assert.NotNull(deserialized);
        Assert.Equal(ProvenanceSignatureAlgorithm.Ed25519, deserialized.Algorithm);
        Assert.True(ProvenanceVerifier.Verify(deserialized, Photo, pub).IsValid);

        var chain = ProvenanceChainBuilder.StartCapture(SampleManifest(), priv);
        var link = chain.Assertions[0];
        var legacyChainJson = JsonSerializer.Serialize(
            new
            {
                assertions = new[]
                {
                    new
                    {
                        assertion = link.Assertion,
                        signatureBase64 = link.SignatureBase64,
                        signerPublicKeyBase64 = link.SignerPublicKeyBase64,
                    },
                },
            },
            webOptions);

        var deserializedChain = JsonSerializer.Deserialize(legacyChainJson, ProvenanceTestJsonContext.Default.ProvenanceChain);
        Assert.NotNull(deserializedChain);
        Assert.Equal(ProvenanceSignatureAlgorithm.Ed25519, deserializedChain.Assertions[0].Algorithm);
        Assert.True(ProvenanceChainVerifier.Verify(deserializedChain, Photo).IsValid);
    }

    [Theory]
    [InlineData(ProvenanceSignatureAlgorithm.MlDsa65)]
    [InlineData(ProvenanceSignatureAlgorithm.CompositeEd25519MlDsa65)]
    public void Pqc_and_composite_manifests_round_trip_json_and_detect_tampering(ProvenanceSignatureAlgorithm algorithm)
    {
        var (priv, pub) = GenerateKeys(algorithm);
        var signed = ProvenanceSigner.Sign(SampleManifest(), priv, algorithm);

        var json = JsonSerializer.Serialize(signed, ProvenanceTestJsonContext.Default.SignedProvenance);
        using (var doc = JsonDocument.Parse(json))
        {
            Assert.Equal(algorithm.ToWireId(), doc.RootElement.GetProperty("algorithm").GetString());
        }

        var roundTripped = JsonSerializer.Deserialize(json, ProvenanceTestJsonContext.Default.SignedProvenance);
        Assert.NotNull(roundTripped);
        Assert.Equal(algorithm, roundTripped.Algorithm);
        Assert.True(ProvenanceVerifier.VerifySignature(roundTripped, pub).IsValid);
        Assert.Equal(ProvenanceStatus.Valid, ProvenanceVerifier.Verify(roundTripped, Photo, pub).Status);

        var tamperedManifest = roundTripped with { Manifest = roundTripped.Manifest with { DeviceId = "spoofed" } };
        Assert.Equal(ProvenanceStatus.SignatureInvalid, ProvenanceVerifier.VerifySignature(tamperedManifest, pub).Status);
        Assert.Equal(ProvenanceStatus.ContentMismatch, ProvenanceVerifier.Verify(roundTripped, Redacted, pub).Status);
        Assert.Equal(ProvenanceStatus.Malformed, ProvenanceVerifier.VerifySignature(roundTripped with { SignatureBase64 = "bad!!" }, pub).Status);
        Assert.Equal(ProvenanceStatus.Malformed, ProvenanceVerifier.VerifySignature(roundTripped with { Algorithm = (ProvenanceSignatureAlgorithm)99 }, pub).Status);
    }

    [Fact]
    public void Single_manifest_downgrade_attacks_and_policies_are_enforced()
    {
        var (edPriv, edPub) = Ed25519Signing.GenerateKeyPair();
        var (mlPriv, mlPub) = MlDsa65Signing.GenerateKeyPair();
        var (compPriv, compPub) = CompositeProvenanceSigning.GenerateKeyPair();
        var (compEdPub, _) = CompositeProvenanceSigning.SplitPublicKey(compPub);

        var edSigned = ProvenanceSigner.Sign(SampleManifest(), edPriv);
        var mlSigned = ProvenanceSigner.Sign(SampleManifest(), new ProvenanceSigningKey(mlPriv, ProvenanceSignatureAlgorithm.MlDsa65));
        var compSigned = ProvenanceSigner.Sign(SampleManifest(), new ProvenanceSigningKey(compPriv, ProvenanceSignatureAlgorithm.CompositeEd25519MlDsa65));

        // Re-labeling an ML-DSA-65 or composite payload as Ed25519 fails verification.
        Assert.Equal(
            ProvenanceStatus.SignatureInvalid,
            ProvenanceVerifier.VerifySignature(mlSigned with { Algorithm = ProvenanceSignatureAlgorithm.Ed25519 }, mlPub).Status);
        Assert.Equal(
            ProvenanceStatus.SignatureInvalid,
            ProvenanceVerifier.VerifySignature(compSigned with { Algorithm = ProvenanceSignatureAlgorithm.Ed25519 }, compPub).Status);

        // Stripping the ML-DSA-65 half of a composite signature fails Ed25519 verification due to domain separation.
        var (strippedEdSig, _) = CompositeProvenanceSigning.SplitSignature(Convert.FromBase64String(compSigned.SignatureBase64));
        var stripped = new SignedProvenance(compSigned.Manifest, Convert.ToBase64String(strippedEdSig));
        Assert.Equal(ProvenanceStatus.SignatureInvalid, ProvenanceVerifier.VerifySignature(stripped, compEdPub).Status);

        // Policy enforcement rejects Ed25519 when post-quantum is required, accepting ML-DSA-65 and composite.
        var pqcOnly = new ProvenanceVerificationOptions { RequirePostQuantum = true };
        Assert.Equal(ProvenanceStatus.AlgorithmNotAllowed, ProvenanceVerifier.VerifySignature(edSigned, edPub, pqcOnly).Status);
        Assert.Equal(ProvenanceStatus.Valid, ProvenanceVerifier.VerifySignature(mlSigned, mlPub, pqcOnly).Status);
        Assert.Equal(ProvenanceStatus.Valid, ProvenanceVerifier.VerifySignature(compSigned, compPub, pqcOnly).Status);

        // Pinned verification keys reject cross-algorithm downgrade with AlgorithmNotAllowed.
        var pinnedCompositeKey = new ProvenanceVerificationKey(compPub, ProvenanceSignatureAlgorithm.CompositeEd25519MlDsa65);
        Assert.Equal(ProvenanceStatus.Valid, ProvenanceVerifier.Verify(compSigned, Photo, pinnedCompositeKey).Status);
        Assert.Equal(ProvenanceStatus.AlgorithmNotAllowed, ProvenanceVerifier.Verify(edSigned, Photo, pinnedCompositeKey).Status);
        Assert.Throws<ArgumentException>(() => new ProvenanceVerificationKey(edPub, ProvenanceSignatureAlgorithm.MlDsa65));
    }

    [Fact]
    public void Pqc_and_composite_chains_verify_and_detect_component_tamper()
    {
        var (mlCapPriv, mlCapPub) = MlDsa65Signing.GenerateKeyPair();
        var (compEditPriv, compEditPub) = CompositeProvenanceSigning.GenerateKeyPair();
        var (mlSyncPriv, mlSyncPub) = MlDsa65Signing.GenerateKeyPair();

        var chain = ProvenanceChainBuilder.StartCapture(SampleManifest(), mlCapPriv, ProvenanceSignatureAlgorithm.MlDsa65);
        chain = ProvenanceChainBuilder.AppendEdit(
            chain,
            EditStep(Redacted, 5),
            new ProvenanceSigningKey(compEditPriv, ProvenanceSignatureAlgorithm.CompositeEd25519MlDsa65));
        chain = ProvenanceChainBuilder.AppendSync(
            chain,
            SyncStep(15),
            new ProvenanceSigningKey(mlSyncPriv, ProvenanceSignatureAlgorithm.MlDsa65));

        var json = JsonSerializer.Serialize(chain, ProvenanceTestJsonContext.Default.ProvenanceChain);
        var roundTripped = JsonSerializer.Deserialize(json, ProvenanceTestJsonContext.Default.ProvenanceChain)!;

        var pqcTrust = new ProvenanceTrustOptions([mlCapPub, compEditPub, mlSyncPub], ProvenanceTrustPolicy.EveryStep)
        {
            RequirePostQuantum = true,
        };
        Assert.True(ProvenanceChainVerifier.VerifyChain(roundTripped, pqcTrust).IsValid);
        Assert.Equal(ProvenanceChainStatus.Valid, ProvenanceChainVerifier.Verify(roundTripped, Redacted, pqcTrust).Status);

        // Tamper only the ML-DSA-65 half of step 1's composite signature.
        var step1Sig = Convert.FromBase64String(roundTripped.Assertions[1].SignatureBase64);
        step1Sig[Ed25519Signing.SignatureSize + 5] ^= 0x01;
        var brokenStep1 = roundTripped.Assertions[1] with { SignatureBase64 = Convert.ToBase64String(step1Sig) };
        var brokenChain = new ProvenanceChain([roundTripped.Assertions[0], brokenStep1, roundTripped.Assertions[2]]);

        var result = ProvenanceChainVerifier.VerifyChain(brokenChain, pqcTrust);
        Assert.Equal(ProvenanceChainStatus.SignatureInvalid, result.Status);
        Assert.Equal(1, result.BreakIndex);
    }

    [Fact]
    public void Trust_options_require_post_quantum_across_every_chain_step()
    {
        var (edPriv, edPub) = Ed25519Signing.GenerateKeyPair();
        var (mlPriv, mlPub) = MlDsa65Signing.GenerateKeyPair();

        var mixed = ProvenanceChainBuilder.StartCapture(SampleManifest(), mlPriv, ProvenanceSignatureAlgorithm.MlDsa65);
        mixed = ProvenanceChainBuilder.AppendEdit(mixed, EditStep(Redacted, 5), edPriv);

        Assert.True(ProvenanceChainVerifier.Verify(mixed, Redacted).IsValid);

        var genesisOnlyPqc = new ProvenanceTrustOptions([mlPub], ProvenanceTrustPolicy.GenesisOnly)
        {
            RequirePostQuantum = true,
        };
        var rejected = ProvenanceChainVerifier.VerifyChain(mixed, genesisOnlyPqc);
        Assert.Equal(ProvenanceChainStatus.AlgorithmNotAllowed, rejected.Status);
        Assert.Equal(1, rejected.BreakIndex);

        var legacyChain = ProvenanceChainBuilder.StartCapture(SampleManifest(), edPriv);
        var legacyRejected = ProvenanceChainVerifier.VerifyChain(
            legacyChain,
            new ProvenanceTrustOptions([edPub]) { RequirePostQuantum = true });
        Assert.Equal(ProvenanceChainStatus.AlgorithmNotAllowed, legacyRejected.Status);
        Assert.Equal(0, legacyRejected.BreakIndex);
    }

    [Fact]
    public void Trust_options_allowed_algorithms_restrict_chain_to_composite()
    {
        var (mlPriv, mlPub) = MlDsa65Signing.GenerateKeyPair();
        var (compPriv, compPub) = CompositeProvenanceSigning.GenerateKeyPair();
        var compositeOnly = new ProvenanceTrustOptions([mlPub, compPub], ProvenanceTrustPolicy.GenesisOnly)
        {
            AllowedAlgorithms = [ProvenanceSignatureAlgorithm.CompositeEd25519MlDsa65],
        };

        var mlChain = ProvenanceChainBuilder.StartCapture(SampleManifest(), mlPriv, ProvenanceSignatureAlgorithm.MlDsa65);
        var mlRejected = ProvenanceChainVerifier.VerifyChain(mlChain, compositeOnly);
        Assert.Equal(ProvenanceChainStatus.AlgorithmNotAllowed, mlRejected.Status);
        Assert.Equal(0, mlRejected.BreakIndex);

        var pureComposite = ProvenanceChainBuilder.StartCapture(
            SampleManifest(),
            compPriv,
            ProvenanceSignatureAlgorithm.CompositeEd25519MlDsa65);
        Assert.True(ProvenanceChainVerifier.VerifyChain(pureComposite, compositeOnly).IsValid);
    }

    [Fact]
    public void Invalid_policy_and_undefined_chain_algorithm_are_guarded()
    {
        var (mlPriv, mlPub) = MlDsa65Signing.GenerateKeyPair();
        var chain = ProvenanceChainBuilder.StartCapture(SampleManifest(), mlPriv, ProvenanceSignatureAlgorithm.MlDsa65);

        Assert.Throws<ArgumentException>(() => ProvenanceChainVerifier.VerifyChain(
            chain,
            new ProvenanceTrustOptions([mlPub]) { AllowedAlgorithms = [] }));
        Assert.Throws<ArgumentException>(() => ProvenanceChainVerifier.VerifyChain(
            chain,
            new ProvenanceTrustOptions([mlPub]) { AllowedAlgorithms = [(ProvenanceSignatureAlgorithm)99] }));

        var badAlgoChain = new ProvenanceChain([chain.Assertions[0] with { Algorithm = (ProvenanceSignatureAlgorithm)99 }]);
        var result = ProvenanceChainVerifier.VerifyChain(badAlgoChain);
        Assert.Equal(ProvenanceChainStatus.Malformed, result.Status);
        Assert.Equal(0, result.BreakIndex);
    }

    private static (byte[] PrivateKey, byte[] PublicKey) GenerateKeys(ProvenanceSignatureAlgorithm algorithm) => algorithm switch
    {
        ProvenanceSignatureAlgorithm.Ed25519 => Ed25519Signing.GenerateKeyPair(),
        ProvenanceSignatureAlgorithm.MlDsa65 => MlDsa65Signing.GenerateKeyPair(),
        ProvenanceSignatureAlgorithm.CompositeEd25519MlDsa65 => CompositeProvenanceSigning.GenerateKeyPair(),
        _ => throw new ArgumentOutOfRangeException(nameof(algorithm)),
    };
}
