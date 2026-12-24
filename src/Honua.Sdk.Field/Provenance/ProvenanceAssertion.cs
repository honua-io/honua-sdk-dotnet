// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Globalization;
using System.Text;

namespace Honua.Sdk.Field.Provenance;

/// <summary>Lifecycle action recorded by a provenance chain assertion.</summary>
public enum ProvenanceAction
{
    /// <summary>Originating asset capture at genesis.</summary>
    Capture,

    /// <summary>Edit or redaction producing updated content.</summary>
    Edit,

    /// <summary>Synchronization of the asset to a remote server.</summary>
    Sync,
}

/// <summary>One signed link in a hash-linked provenance chain of custody.</summary>
public sealed record ProvenanceAssertion
{
    /// <summary>Assertion format version identifier.</summary>
    public const string Version = "HPRA1";

    /// <summary>Zero-based position of this assertion in the chain.</summary>
    public required int Sequence { get; init; }

    /// <summary>Lifecycle action recorded by this assertion.</summary>
    public required ProvenanceAction Action { get; init; }

    /// <summary>Lowercase-hex SHA-256 digest of the content as of this step.</summary>
    public required string ContentSha256 { get; init; }

    /// <summary>Lowercase-hex SHA-256 link hash of the preceding assertion, or null at genesis.</summary>
    public string? PriorAssertionSha256 { get; init; }

    /// <summary>UTC timestamp when this step occurred.</summary>
    public required DateTimeOffset TimestampUtc { get; init; }

    /// <summary>Identifier of the actor performing this step.</summary>
    public required string ActorId { get; init; }

    /// <summary>Stable identifier of the device performing this step.</summary>
    public required string DeviceId { get; init; }

    /// <summary>Latitude in decimal degrees when a position was available.</summary>
    public double? Latitude { get; init; }

    /// <summary>Longitude in decimal degrees when a position was available.</summary>
    public double? Longitude { get; init; }

    /// <summary>Horizontal accuracy in metres for the bound position when known.</summary>
    public double? AccuracyMeters { get; init; }

    /// <summary>Optional human-readable note describing the step.</summary>
    public string? Note { get; init; }

    /// <summary>Produces the canonical deterministic UTF-8 byte encoding signed and hash-linked.</summary>
    public byte[] ToCanonicalBytes()
    {
        CanonicalText.RequireOneLine(ContentSha256, PriorAssertionSha256, ActorId, DeviceId);
        var builder = new StringBuilder();
        builder.Append(Version).Append('\n');
        builder.Append("seq=").Append(Sequence.ToString(CultureInfo.InvariantCulture)).Append('\n');
        builder.Append("action=").Append(Action).Append('\n');
        builder.Append("content=").Append(ContentSha256).Append('\n');
        builder.Append("prior=").Append(PriorAssertionSha256 ?? string.Empty).Append('\n');
        builder.Append("at=").Append(TimestampUtc.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture)).Append('\n');
        builder.Append("actor=").Append(ActorId).Append('\n');
        builder.Append("device=").Append(DeviceId).Append('\n');
        builder.Append("lat=").Append(Format(Latitude)).Append('\n');
        builder.Append("lon=").Append(Format(Longitude)).Append('\n');
        builder.Append("acc=").Append(Format(AccuracyMeters)).Append('\n');
        builder.Append("note=").Append(Note ?? string.Empty);
        return CanonicalText.Encode(builder);
    }

    /// <summary>Computes the lowercase-hex SHA-256 link hash of this assertion's canonical bytes.</summary>
    public string LinkHash() => ContentHash.Sha256Hex(ToCanonicalBytes());

    private static string Format(double? value)
        => value?.ToString("R", CultureInfo.InvariantCulture) ?? string.Empty;
}

/// <summary>A provenance assertion paired with its Base64 signature, signer public key, and signature algorithm.</summary>
public sealed record SignedProvenanceAssertion(
    ProvenanceAssertion Assertion,
    string SignatureBase64,
    string SignerPublicKeyBase64)
{
    /// <summary>Signature algorithm used to produce the assertion signature.</summary>
    public ProvenanceSignatureAlgorithm Algorithm { get; init; } = ProvenanceSignatureAlgorithm.Ed25519;
}
