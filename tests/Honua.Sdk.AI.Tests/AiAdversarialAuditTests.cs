// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Text.Json;
using Honua.Sdk.AI.Internal;
using Xunit;

namespace Honua.Sdk.AI.Tests;

public sealed class AiAdversarialAuditTests
{
    [Theory]
    [InlineData("X-Amz-Signature", "deadbeef")]
    [InlineData("X-Amz-Security-Token", "aws-session-tok")]
    [InlineData("X-Amz-Credential", "AKIAIOSFODNN7EXAMPLE")]
    [InlineData("X-Goog-Signature", "gcp-sig")]
    [InlineData("X-Goog-Credential", "svc@example.iam.gserviceaccount.com")]
    public void SanitizeElement_RedactsCloudPresignedQuerySecrets(string paramName, string secretValue)
    {
        var json = $$"""{"url":"https://bucket.example.com/file.tif?{{paramName}}={{secretValue}}&ok=1"}""";
        using var doc = JsonDocument.Parse(json);

        var sanitized = HonuaJsonSanitizer.SanitizeElement(doc.RootElement);
        var url = sanitized.GetProperty("url").GetString()!;

        Assert.DoesNotContain(secretValue, url, StringComparison.Ordinal);
        Assert.Contains("ok=1", url, StringComparison.Ordinal);
    }
}
