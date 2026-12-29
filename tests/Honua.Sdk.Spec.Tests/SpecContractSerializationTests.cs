// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Text.Json;
using Honua.Sdk.Spec.Models;
using Honua.Sdk.Spec.Tests.Fixtures;

namespace Honua.Sdk.Spec.Tests;

public sealed class SpecContractSerializationTests
{
    [Fact]
    public void SpecDocumentRequest_SerializesWithServerContractShape()
    {
        var fixture = SpecFixtureReader.ReadJson("spec-document-request.json");
        var request = JsonSerializer.Deserialize(fixture, SpecJsonContext.Default.SpecDocumentRequest);

        var json = JsonSerializer.Serialize(request, SpecJsonContext.Default.SpecDocumentRequest);

        Assert.NotNull(request);
        Assert.Equal(2, request!.Nodes.Count);
        Assert.Contains("\"grammarVersion\":\"spec/v1\"", json, StringComparison.Ordinal);
        Assert.Contains("\"processFamilyVersion\":\"process/v1\"", json, StringComparison.Ordinal);
        Assert.Contains("\"kind\":\"Compute\"", json, StringComparison.Ordinal);
        Assert.Contains("\"cacheMode\":\"Bypass\"", json, StringComparison.Ordinal);
        Assert.Contains("\"nondeterministic\":true", json, StringComparison.Ordinal);
    }

    [Fact]
    public void SpecApplyEvent_RoundTripsServerEventShape()
    {
        var json = SpecFixtureReader.ReadJson("spec-apply-event.json");

        var evt = JsonSerializer.Deserialize(json, SpecJsonContext.Default.SpecApplyEvent);

        Assert.NotNull(evt);
        Assert.Equal(2, evt!.Sequence);
        Assert.Equal(SpecApplyEventKind.Succeeded, evt.Kind);
        Assert.Equal("apply-1", evt.ApplyToken);
        Assert.Equal("buffer", evt.NodeId);
        Assert.Equal(42.5, evt.ActualCost?.DurationMs);
    }

    [Fact]
    public void ValueFromALaterServer_LeavesTheReplyReadable()
    {
        var applied = JsonSerializer.Deserialize(
            """{"sequence":1,"kind":"Paused","applyToken":"apply-1","timestamp":"2026-01-02T03:04:05Z","diagnostic":{"code":"c","message":"m","severity":"Critical"}}""",
            SpecJsonContext.Default.SpecApplyEvent);
        var node = JsonSerializer.Deserialize(
            """{"id":"n","kind":"Dashboard"}""", SpecJsonContext.Default.SpecNodeRequest);

        Assert.Equal(SpecApplyEventKind.Unknown, applied!.Kind);
        Assert.Equal(SpecDiagnosticSeverity.Unknown, applied.Diagnostic!.Severity);
        Assert.Equal(SpecResourceKind.Unknown, node!.Kind);
    }
}
