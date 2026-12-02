// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

namespace Honua.Sdk.Field.Provenance;

/// <summary>Metadata for appending an edit assertion to a provenance chain.</summary>
public sealed record ProvenanceEditStep
{
    /// <summary>Lowercase-hex SHA-256 digest of the content after the edit.</summary>
    public required string NewContentSha256 { get; init; }

    /// <summary>UTC timestamp when the edit occurred.</summary>
    public required DateTimeOffset EditedAtUtc { get; init; }

    /// <summary>Identifier of the actor who performed the edit.</summary>
    public required string ActorId { get; init; }

    /// <summary>Stable identifier of the device where the edit occurred.</summary>
    public required string DeviceId { get; init; }

    /// <summary>Optional human-readable note describing the edit.</summary>
    public string? Note { get; init; }
}

/// <summary>Metadata for appending a sync assertion to a provenance chain.</summary>
public sealed record ProvenanceSyncStep
{
    /// <summary>UTC timestamp when synchronization occurred.</summary>
    public required DateTimeOffset SyncedAtUtc { get; init; }

    /// <summary>Identifier of the actor or service performing synchronization.</summary>
    public required string ActorId { get; init; }

    /// <summary>Stable identifier of the device performing synchronization.</summary>
    public required string DeviceId { get; init; }

    /// <summary>Optional human-readable note describing synchronization.</summary>
    public string? Note { get; init; }
}

/// <summary>Builds hash-linked provenance chains one signed Ed25519 assertion at a time.</summary>
public static class ProvenanceChainBuilder
{
    /// <summary>Starts a chain with a signed genesis capture assertion.</summary>
    public static ProvenanceChain StartCapture(CaptureProvenance capture, byte[] privateKey)
    {
        ArgumentNullException.ThrowIfNull(capture);
        ArgumentException.ThrowIfNullOrWhiteSpace(capture.ContentSha256);
        ArgumentException.ThrowIfNullOrWhiteSpace(capture.CapturingUserId);
        ArgumentException.ThrowIfNullOrWhiteSpace(capture.DeviceId);
        ArgumentNullException.ThrowIfNull(privateKey);

        var assertion = new ProvenanceAssertion
        {
            Sequence = 0,
            Action = ProvenanceAction.Capture,
            ContentSha256 = capture.ContentSha256,
            PriorAssertionSha256 = null,
            TimestampUtc = capture.CapturedAtUtc,
            ActorId = capture.CapturingUserId,
            DeviceId = capture.DeviceId,
            Latitude = capture.Latitude,
            Longitude = capture.Longitude,
            AccuracyMeters = capture.AccuracyMeters,
        };

        return new ProvenanceChain([Sign(assertion, privateKey)]);
    }

    /// <summary>Appends a signed edit assertion hash-linked to the current head of the chain.</summary>
    public static ProvenanceChain AppendEdit(ProvenanceChain chain, ProvenanceEditStep edit, byte[] privateKey)
    {
        ArgumentNullException.ThrowIfNull(chain);
        ArgumentNullException.ThrowIfNull(edit);
        ArgumentException.ThrowIfNullOrWhiteSpace(edit.NewContentSha256);
        ArgumentException.ThrowIfNullOrWhiteSpace(edit.ActorId);
        ArgumentException.ThrowIfNullOrWhiteSpace(edit.DeviceId);
        ArgumentNullException.ThrowIfNull(privateKey);

        var head = chain.Head
            ?? throw new InvalidOperationException("Cannot append to an empty chain; start with a capture.");

        var next = new ProvenanceAssertion
        {
            Sequence = head.Assertion.Sequence + 1,
            Action = ProvenanceAction.Edit,
            ContentSha256 = edit.NewContentSha256,
            PriorAssertionSha256 = head.Assertion.LinkHash(),
            TimestampUtc = edit.EditedAtUtc,
            ActorId = edit.ActorId,
            DeviceId = edit.DeviceId,
            Note = edit.Note,
        };

        return AppendSigned(chain, next, privateKey);
    }

    /// <summary>Appends a signed sync assertion carrying forward the head content hash.</summary>
    public static ProvenanceChain AppendSync(ProvenanceChain chain, ProvenanceSyncStep sync, byte[] privateKey)
    {
        ArgumentNullException.ThrowIfNull(chain);
        ArgumentNullException.ThrowIfNull(sync);
        ArgumentException.ThrowIfNullOrWhiteSpace(sync.ActorId);
        ArgumentException.ThrowIfNullOrWhiteSpace(sync.DeviceId);
        ArgumentNullException.ThrowIfNull(privateKey);

        var head = chain.Head
            ?? throw new InvalidOperationException("Cannot sync an empty chain; start with a capture.");

        var next = new ProvenanceAssertion
        {
            Sequence = head.Assertion.Sequence + 1,
            Action = ProvenanceAction.Sync,
            ContentSha256 = head.Assertion.ContentSha256,
            PriorAssertionSha256 = head.Assertion.LinkHash(),
            TimestampUtc = sync.SyncedAtUtc,
            ActorId = sync.ActorId,
            DeviceId = sync.DeviceId,
            Note = sync.Note,
        };

        return AppendSigned(chain, next, privateKey);
    }

    private static ProvenanceChain AppendSigned(ProvenanceChain chain, ProvenanceAssertion next, byte[] privateKey)
    {
        var appended = new List<SignedProvenanceAssertion>(chain.Assertions) { Sign(next, privateKey) };
        return new ProvenanceChain(appended);
    }

    private static SignedProvenanceAssertion Sign(ProvenanceAssertion assertion, byte[] privateKey)
    {
        var signature = Ed25519Signing.Sign(assertion.ToCanonicalBytes(), privateKey);
        var publicKey = Ed25519Signing.PublicKeyFromPrivate(privateKey);
        return new SignedProvenanceAssertion(
            assertion,
            Convert.ToBase64String(signature),
            Convert.ToBase64String(publicKey));
    }
}
