// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Text.Json;
using System.Text.Json.Serialization;

namespace Honua.Sdk.Field.Provenance;

/// <summary>Signature algorithm used to sign and verify capture provenance payloads.</summary>
[JsonConverter(typeof(ProvenanceSignatureAlgorithmJsonConverter))]
public enum ProvenanceSignatureAlgorithm
{
    /// <summary>Classical Ed25519 signature algorithm.</summary>
    Ed25519 = 0,

    /// <summary>FIPS 204 pure ML-DSA-65 post-quantum signature algorithm.</summary>
    MlDsa65 = 1,

    /// <summary>Composite hybrid Ed25519 and FIPS 204 ML-DSA-65 signature algorithm requiring both signatures to verify.</summary>
    CompositeEd25519MlDsa65 = 2,
}

/// <summary>AOT-safe JSON converter serializing provenance signature algorithms as canonical wire identifiers.</summary>
public sealed class ProvenanceSignatureAlgorithmJsonConverter : JsonConverter<ProvenanceSignatureAlgorithm>
{
    /// <summary>Reads a provenance signature algorithm from its canonical wire identifier or defined numeric value.</summary>
    public override ProvenanceSignatureAlgorithm Read(
        ref Utf8JsonReader reader,
        Type typeToConvert,
        JsonSerializerOptions options)
    {
        if (reader.TokenType == JsonTokenType.String)
        {
            var raw = reader.GetString();
            if (ProvenanceSignatureAlgorithms.TryParseWireId(raw, out var parsed))
            {
                return parsed;
            }

            throw new JsonException($"Unknown provenance signature algorithm '{raw}'.");
        }

        if (reader.TokenType == JsonTokenType.Number && reader.TryGetInt32(out var numeric))
        {
            var candidate = (ProvenanceSignatureAlgorithm)numeric;
            if (ProvenanceSignatureAlgorithms.IsDefined(candidate))
            {
                return candidate;
            }

            throw new JsonException($"Unknown provenance signature algorithm value '{numeric}'.");
        }

        throw new JsonException($"Unexpected token '{reader.TokenType}' when reading provenance signature algorithm.");
    }

    /// <summary>Writes a provenance signature algorithm as its canonical wire identifier.</summary>
    public override void Write(
        Utf8JsonWriter writer,
        ProvenanceSignatureAlgorithm value,
        JsonSerializerOptions options)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.WriteStringValue(value.ToWireId());
    }
}

/// <summary>Canonical wire identifiers, parsing helpers, and metadata for provenance signature algorithms.</summary>
public static class ProvenanceSignatureAlgorithms
{
    /// <summary>Canonical wire identifier for classical Ed25519 signatures.</summary>
    public const string Ed25519WireId = "ed25519";

    /// <summary>Canonical wire identifier for FIPS 204 pure ML-DSA-65 signatures.</summary>
    public const string MlDsa65WireId = "ml-dsa-65";

    /// <summary>Canonical wire identifier for composite hybrid Ed25519 and ML-DSA-65 signatures.</summary>
    public const string CompositeEd25519MlDsa65WireId = "ed25519+ml-dsa-65";

    /// <summary>Returns the canonical wire identifier for a provenance signature algorithm.</summary>
    public static string ToWireId(this ProvenanceSignatureAlgorithm algorithm) => algorithm switch
    {
        ProvenanceSignatureAlgorithm.Ed25519 => Ed25519WireId,
        ProvenanceSignatureAlgorithm.MlDsa65 => MlDsa65WireId,
        ProvenanceSignatureAlgorithm.CompositeEd25519MlDsa65 => CompositeEd25519MlDsa65WireId,
        _ => throw new ArgumentOutOfRangeException(nameof(algorithm), algorithm, "Unsupported provenance signature algorithm."),
    };

    /// <summary>Attempts to parse a canonical wire identifier into a provenance signature algorithm.</summary>
    public static bool TryParseWireId(string? wireId, out ProvenanceSignatureAlgorithm algorithm)
    {
        if (string.Equals(wireId, Ed25519WireId, StringComparison.OrdinalIgnoreCase))
        {
            algorithm = ProvenanceSignatureAlgorithm.Ed25519;
            return true;
        }

        if (string.Equals(wireId, MlDsa65WireId, StringComparison.OrdinalIgnoreCase))
        {
            algorithm = ProvenanceSignatureAlgorithm.MlDsa65;
            return true;
        }

        if (string.Equals(wireId, CompositeEd25519MlDsa65WireId, StringComparison.OrdinalIgnoreCase))
        {
            algorithm = ProvenanceSignatureAlgorithm.CompositeEd25519MlDsa65;
            return true;
        }

        algorithm = default;
        return false;
    }

    /// <summary>Parses a canonical wire identifier into a provenance signature algorithm.</summary>
    public static ProvenanceSignatureAlgorithm ParseWireId(string wireId)
    {
        ArgumentNullException.ThrowIfNull(wireId);
        if (TryParseWireId(wireId, out var algorithm))
        {
            return algorithm;
        }

        throw new ArgumentException($"Unsupported provenance signature algorithm '{wireId}'.", nameof(wireId));
    }

    /// <summary>Returns whether the algorithm provides post-quantum signature security.</summary>
    public static bool IsPostQuantum(this ProvenanceSignatureAlgorithm algorithm)
        => algorithm is ProvenanceSignatureAlgorithm.MlDsa65 or ProvenanceSignatureAlgorithm.CompositeEd25519MlDsa65;

    /// <summary>Returns whether the algorithm combines a classical and a post-quantum signature.</summary>
    public static bool IsHybrid(this ProvenanceSignatureAlgorithm algorithm)
        => algorithm == ProvenanceSignatureAlgorithm.CompositeEd25519MlDsa65;

    /// <summary>Returns the fixed encoded public key byte length for the algorithm.</summary>
    public static int GetPublicKeySize(this ProvenanceSignatureAlgorithm algorithm) => algorithm switch
    {
        ProvenanceSignatureAlgorithm.Ed25519 => Ed25519Signing.KeySize,
        ProvenanceSignatureAlgorithm.MlDsa65 => MlDsa65Signing.PublicKeySize,
        ProvenanceSignatureAlgorithm.CompositeEd25519MlDsa65 => CompositeProvenanceSigning.PublicKeySize,
        _ => throw new ArgumentOutOfRangeException(nameof(algorithm), algorithm, "Unsupported provenance signature algorithm."),
    };

    /// <summary>Returns the fixed encoded signature byte length for the algorithm.</summary>
    public static int GetSignatureSize(this ProvenanceSignatureAlgorithm algorithm) => algorithm switch
    {
        ProvenanceSignatureAlgorithm.Ed25519 => Ed25519Signing.SignatureSize,
        ProvenanceSignatureAlgorithm.MlDsa65 => MlDsa65Signing.SignatureSize,
        ProvenanceSignatureAlgorithm.CompositeEd25519MlDsa65 => CompositeProvenanceSigning.SignatureSize,
        _ => throw new ArgumentOutOfRangeException(nameof(algorithm), algorithm, "Unsupported provenance signature algorithm."),
    };

    internal static bool IsDefined(ProvenanceSignatureAlgorithm algorithm)
        => algorithm is ProvenanceSignatureAlgorithm.Ed25519
            or ProvenanceSignatureAlgorithm.MlDsa65
            or ProvenanceSignatureAlgorithm.CompositeEd25519MlDsa65;

    internal static void ValidatePrivateKey(byte[] privateKey, ProvenanceSignatureAlgorithm algorithm, string paramName)
    {
        ArgumentNullException.ThrowIfNull(privateKey, paramName);
        var valid = algorithm switch
        {
            ProvenanceSignatureAlgorithm.Ed25519 => privateKey.Length == Ed25519Signing.KeySize,
            ProvenanceSignatureAlgorithm.MlDsa65 => privateKey.Length is MlDsa65Signing.PrivateKeySize or MlDsa65Signing.SeedSize,
            ProvenanceSignatureAlgorithm.CompositeEd25519MlDsa65 =>
                privateKey.Length is CompositeProvenanceSigning.PrivateKeySize or CompositeProvenanceSigning.SeedPrivateKeySize,
            _ => throw new ArgumentOutOfRangeException(nameof(algorithm), algorithm, "Unsupported provenance signature algorithm."),
        };

        if (!valid)
        {
            throw new ArgumentException($"Invalid private key length {privateKey.Length} for {algorithm.ToWireId()}.", paramName);
        }
    }

    internal static byte[] Sign(byte[] message, byte[] privateKey, ProvenanceSignatureAlgorithm algorithm) => algorithm switch
    {
        ProvenanceSignatureAlgorithm.Ed25519 => Ed25519Signing.Sign(message, privateKey),
        ProvenanceSignatureAlgorithm.MlDsa65 => MlDsa65Signing.Sign(message, privateKey),
        ProvenanceSignatureAlgorithm.CompositeEd25519MlDsa65 => CompositeProvenanceSigning.Sign(message, privateKey),
        _ => throw new ArgumentOutOfRangeException(nameof(algorithm), algorithm, "Unsupported provenance signature algorithm."),
    };

    internal static byte[] PublicKeyFromPrivate(byte[] privateKey, ProvenanceSignatureAlgorithm algorithm) => algorithm switch
    {
        ProvenanceSignatureAlgorithm.Ed25519 => Ed25519Signing.PublicKeyFromPrivate(privateKey),
        ProvenanceSignatureAlgorithm.MlDsa65 => MlDsa65Signing.PublicKeyFromPrivate(privateKey),
        ProvenanceSignatureAlgorithm.CompositeEd25519MlDsa65 => CompositeProvenanceSigning.PublicKeyFromPrivate(privateKey),
        _ => throw new ArgumentOutOfRangeException(nameof(algorithm), algorithm, "Unsupported provenance signature algorithm."),
    };

    internal static bool Verify(ProvenanceSignatureInput input, ProvenanceSignatureAlgorithm algorithm) => algorithm switch
    {
        ProvenanceSignatureAlgorithm.Ed25519 => Ed25519Signing.Verify(input.Message, input.Signature, input.PublicKey),
        ProvenanceSignatureAlgorithm.MlDsa65 => MlDsa65Signing.Verify(input.Message, input.Signature, input.PublicKey),
        ProvenanceSignatureAlgorithm.CompositeEd25519MlDsa65 =>
            CompositeProvenanceSigning.Verify(input.Message, input.Signature, input.PublicKey),
        _ => false,
    };
}

internal readonly record struct ProvenanceSignatureInput(byte[] Message, byte[] Signature, byte[] PublicKey);
