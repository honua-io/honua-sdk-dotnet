// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Net;
using System.Net.Sockets;
using System.Text.Json;
using Honua.Sdk.Abstractions;
using Honua.Sdk.Abstractions.Scenes;
using Honua.Sdk.Admin.Extensions;
using Honua.Sdk.AI.Extensions;
using Honua.Sdk.AI.Internal;
using Honua.Sdk.AI.Safety;
using Honua.Sdk.GeoServices.Extensions;
using Honua.Sdk.GeoServices.FeatureServer;
using Honua.Sdk.Processes.Extensions;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using Xunit;

namespace Honua.Sdk.AI.Tests;

public sealed class HonuaAgentSecurityHardeningTests
{
    [Fact]
    public async Task Toolkit_InvokeAsync_FailsClosedWhenTargetOriginIsNull()
    {
        var fs = new Mock<IHonuaFeatureServerClient>(MockBehavior.Strict);
        var toolkit = new HonuaAgentToolkit(new HonuaAgentClients { FeatureServerClient = fs.Object });

        var result = await toolkit.InvokeAsync("honua_describe_layer", ParseArgs("""{"service_id":"parcels","layer_id":0}"""));

        Assert.False(result.Ok);
        Assert.NotNull(result.Error);
        Assert.Equal("agent.safety.origin_not_allowed", result.Error!.Code);
        Assert.Equal("safety", result.Error.Kind);
        fs.VerifyNoOtherCalls();
    }

    [Fact]
    public void AddHonuaAI_InfersTargetOriginFromSingleOriginDiClients()
    {
        var services = new ServiceCollection();
        services.AddHonuaFeatureServer(o => o.BaseAddress = new Uri("https://gis.example.com/honua"));
        services.AddHonuaProcesses(o => o.BaseAddress = new Uri("https://gis.example.com:443/ogc"));
        services.AddHonuaAI();

        using var provider = services.BuildServiceProvider();
        var toolkit = provider.GetRequiredService<HonuaAgentToolkit>();

        Assert.Equal(new Uri("https://gis.example.com/honua"), toolkit.TargetOrigin);
    }

    [Fact]
    public void AddHonuaAI_LeavesTargetOriginNullWhenDiClientsHaveConflictingOrigins()
    {
        var services = new ServiceCollection();
        services.AddHonuaFeatureServer(o => o.BaseAddress = new Uri("https://gis.example.com"));
        services.AddHonuaAdmin(o => o.BaseAddress = new Uri("https://admin.example.com"));
        services.AddHonuaAI();

        using var provider = services.BuildServiceProvider();
        var toolkit = provider.GetRequiredService<HonuaAgentToolkit>();

        Assert.Null(toolkit.TargetOrigin);
    }

    [Fact]
    public void AddHonuaAI_InfersFeatureServerOriginEvenWhenRoutingRegisteredFirst()
    {
        var services = new ServiceCollection();
        services.AddHonuaRouting(o => o.BaseAddress = new Uri("https://routing.example.com"));
        services.AddHonuaFeatureServer(o => o.BaseAddress = new Uri("https://features.example.com"));
        services.AddHonuaAI();

        using var provider = services.BuildServiceProvider();
        var toolkit = provider.GetRequiredService<HonuaAgentToolkit>();

        Assert.Equal(new Uri("https://features.example.com"), toolkit.TargetOrigin);
    }

    [Fact]
    public void AddHonuaAI_InfersSceneClientOriginFromNamedHttpClient()
    {
        var services = new ServiceCollection();
        services.AddHttpClient("HonuaSceneClient", client => client.BaseAddress = new Uri("https://scenes.example.com"));
        services.AddSingleton(new Mock<IHonuaSceneClient>().Object);
        services.AddHonuaAI();

        using var provider = services.BuildServiceProvider();
        var toolkit = provider.GetRequiredService<HonuaAgentToolkit>();

        Assert.Equal(new Uri("https://scenes.example.com"), toolkit.TargetOrigin);
    }

    [Theory]
    [InlineData("https://@gis.example.com")]
    [InlineData("https://[::ffff:93.184.216.34]")]
    [InlineData("https://[::ffff:0:127.0.0.1]")]
    [InlineData("https://[::127.0.0.1]")]
    [InlineData("https://[::10.0.0.1]")]
    [InlineData("https://[64:ff9b::127.0.0.1]")]
    [InlineData("https://[64:ff9b::169.254.169.254]")]
    [InlineData("https://[64:ff9b:1::1]")]
    [InlineData("https://[2002:7f00:1::1]")]
    [InlineData("https://[2002:a9fe:a9fe::1]")]
    [InlineData("https://[100::1]")]
    [InlineData("https://[2001:db8::1]")]
    [InlineData("https://[2001::1]")]
    [InlineData("https://192.0.0.1")]
    [InlineData("https://192.0.2.1")]
    [InlineData("https://192.88.99.1")]
    [InlineData("https://198.51.100.1")]
    [InlineData("https://203.0.113.1")]
    [InlineData("https://2130706433")]
    [InlineData("https://0x7f000001")]
    [InlineData("https://0177.0.0.1")]
    [InlineData("https://127.1")]
    public void ValidateOrigin_BlocksRfc6890ReservedAndNonCanonicalAddresses(string rawAddress)
    {
        var policy = new HonuaAgentSafetyPolicy();
        var ex = Assert.Throws<HonuaAgentSafetyViolation>(() => policy.ValidateOrigin(new Uri(rawAddress), "honua_query_features"));
        Assert.Equal(HonuaSafetyViolationCode.SsrfBlocked, ex.ViolationCode);
    }

    [Theory]
    [InlineData("https://[2606:4700:4700::1111]")]
    [InlineData("https://93.184.216.34")]
    public void ValidateOrigin_PermitsGloballyRoutableIpLiterals(string rawAddress)
    {
        var policy = new HonuaAgentSafetyPolicy();
        var origin = policy.ValidateOrigin(new Uri(rawAddress), "honua_query_features");
        Assert.StartsWith("https://", origin, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ValidateOriginAsync_BlocksPrivateOrEmptyDnsResolvedAddresses()
    {
        var rebindingPolicy = new HonuaAgentSafetyPolicy
        {
            HostAddressResolver = (_, _) => ValueTask.FromResult<IReadOnlyList<IPAddress>>(
                [IPAddress.Parse("93.184.216.34"), IPAddress.Parse("169.254.169.254")]),
        };

        var ex = await Assert.ThrowsAsync<HonuaAgentSafetyViolation>(async () =>
            await rebindingPolicy.ValidateOriginAsync(new Uri("https://gis.example.com"), "honua_query_features"));
        Assert.Equal(HonuaSafetyViolationCode.SsrfBlocked, ex.ViolationCode);

        var nat64Policy = new HonuaAgentSafetyPolicy
        {
            HostAddressResolver = (_, _) => ValueTask.FromResult<IReadOnlyList<IPAddress>>(
                [IPAddress.Parse("64:ff9b::127.0.0.1")]),
        };
        await Assert.ThrowsAsync<HonuaAgentSafetyViolation>(async () =>
            await nat64Policy.ValidateOriginAsync(new Uri("https://gis.example.com"), "honua_query_features"));

        var scopedIpv6 = IPAddress.Parse("2606:4700:4700::1111");
        scopedIpv6.ScopeId = 1;
        var scopedPolicy = new HonuaAgentSafetyPolicy
        {
            HostAddressResolver = (_, _) => ValueTask.FromResult<IReadOnlyList<IPAddress>>([scopedIpv6]),
        };
        await Assert.ThrowsAsync<HonuaAgentSafetyViolation>(async () =>
            await scopedPolicy.ValidateOriginAsync(new Uri("https://gis.example.com"), "honua_query_features"));

        var emptyPolicy = new HonuaAgentSafetyPolicy
        {
            HostAddressResolver = (_, _) => ValueTask.FromResult<IReadOnlyList<IPAddress>>([]),
        };
        await Assert.ThrowsAsync<HonuaAgentSafetyViolation>(async () =>
            await emptyPolicy.ValidateOriginAsync(new Uri("https://gis.example.com"), "honua_query_features"));
    }

    [Fact]
    public async Task ValidateOriginAsync_FailsClosedWhenDnsResolverThrowsSocketException()
    {
        var failingDnsPolicy = new HonuaAgentSafetyPolicy
        {
            HostAddressResolver = (_, _) => ValueTask.FromException<IReadOnlyList<IPAddress>>(new SocketException()),
        };
        var dnsEx = await Assert.ThrowsAsync<HonuaAgentSafetyViolation>(async () =>
            await failingDnsPolicy.ValidateOriginAsync(new Uri("https://gis.example.com"), "honua_query_features"));
        Assert.Equal(HonuaSafetyViolationCode.SsrfBlocked, dnsEx.ViolationCode);
    }

    [Fact]
    public async Task ValidateOriginAsync_PermitsPublicDnsResolvedAddresses()
    {
        var publicPolicy = new HonuaAgentSafetyPolicy
        {
            HostAddressResolver = (_, _) => ValueTask.FromResult<IReadOnlyList<IPAddress>>(
                [IPAddress.Parse("93.184.216.34"), IPAddress.Parse("2606:4700:4700::1111")]),
        };
        var origin = await publicPolicy.ValidateOriginAsync(new Uri("https://gis.example.com"), "honua_query_features");
        Assert.Equal("https://gis.example.com", origin);
    }

    [Fact]
    public void CreateNoRedirectHttpHandler_DisablesAutoRedirects()
    {
        using var handler = HonuaAgentSafetyPolicy.CreateNoRedirectHttpHandler();
        var sockets = Assert.IsType<SocketsHttpHandler>(handler);
        Assert.False(sockets.AllowAutoRedirect);
    }

    [Fact]
    public void SanitizeJsonElement_ScrubsEmbeddedCredentialsInStringValues()
    {
        using var doc = JsonDocument.Parse("""
            {
              "url": "https://gis.example.com/tiles?token=secret-jwt-123&layer=0&api_key=k999&access_token=at-456",
              "header": "Failed with Bearer eyJhbGciOiJIUzI1NiJ9.abc.def and Basic dXNlcjpwYXNz",
              "databaseEndpoint": "postgres://admin:s3cr3t@db.example.com:5432/honua",
              "description": "Basic parcels layer",
              "title": "Basic Overview",
              "httpLine": "Authorization: Basic c2VjcmV0",
              "safeEmail": "alice@example.com",
              "safeUrl": "https://gis.example.com/scenes/maui/tileset.json"
            }
            """);

        var sanitized = HonuaAgentSafetyPolicy.SanitizeJsonElement(doc.RootElement);
        var url = sanitized.GetProperty("url").GetString()!;
        Assert.Contains("token=[REDACTED]", url, StringComparison.Ordinal);
        Assert.Contains("api_key=[REDACTED]", url, StringComparison.Ordinal);
        Assert.Contains("access_token=[REDACTED]", url, StringComparison.Ordinal);
        Assert.Contains("layer=0", url, StringComparison.Ordinal);
        Assert.DoesNotContain("secret-jwt-123", url, StringComparison.Ordinal);
        Assert.DoesNotContain("k999", url, StringComparison.Ordinal);
        Assert.DoesNotContain("at-456", url, StringComparison.Ordinal);

        var header = sanitized.GetProperty("header").GetString()!;
        Assert.Contains("Bearer [REDACTED]", header, StringComparison.Ordinal);
        Assert.Contains("Basic [REDACTED]", header, StringComparison.Ordinal);
        Assert.DoesNotContain("eyJhbGciOiJIUzI1NiJ9", header, StringComparison.Ordinal);
        Assert.DoesNotContain("dXNlcjpwYXNz", header, StringComparison.Ordinal);

        Assert.Equal("postgres://[REDACTED]@db.example.com:5432/honua", sanitized.GetProperty("databaseEndpoint").GetString());
        Assert.Equal("Basic parcels layer", sanitized.GetProperty("description").GetString());
        Assert.Equal("Basic Overview", sanitized.GetProperty("title").GetString());
        Assert.Equal("Authorization: Basic [REDACTED]", sanitized.GetProperty("httpLine").GetString());
        Assert.Equal("alice@example.com", sanitized.GetProperty("safeEmail").GetString());
        Assert.Equal("https://gis.example.com/scenes/maui/tileset.json", sanitized.GetProperty("safeUrl").GetString());

        var longInput = "Basic " + new string('a', 30_000);
        Assert.Equal(longInput, HonuaJsonSanitizer.ScrubStringValue(longInput));
    }

    [Fact]
    public void ErrorSerializer_ScrubsSafetyAndReceiptFieldErrorMessages()
    {
        var safety = new HonuaAgentSafetyViolation(new HonuaSafetyViolationInfo
        {
            ViolationCode = HonuaSafetyViolationCode.SsrfBlocked,
            ToolName = "honua_query_features",
            Message = "Blocked https://user:pw@gis.example.com?token=secret123",
            Guidance = "Remove Bearer eyJsecretGuidance99 from request.",
        });
        var serializedSafety = HonuaToolErrorSerializer.Serialize(safety);
        Assert.DoesNotContain("user:pw", serializedSafety.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("secret123", serializedSafety.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("eyJsecretGuidance99", serializedSafety.Guidance, StringComparison.Ordinal);

        var receiptEx = new HonuaAgentToolkitTests.FakeReceiptException(new HonuaFailureReceipt
        {
            Kind = HonuaFailureKind.Validation,
            Code = "INVALID_PARAM",
            FieldErrors = [new HonuaFieldFailure { Path = "/url", Message = "Invalid https://u:p@host/p?api_key=k123" }],
        });
        var serializedReceipt = HonuaToolErrorSerializer.Serialize(receiptEx);
        var fieldMsg = Assert.Single(serializedReceipt.FieldErrors!).Message!;
        Assert.DoesNotContain("u:p", fieldMsg, StringComparison.Ordinal);
        Assert.DoesNotContain("k123", fieldMsg, StringComparison.Ordinal);
        Assert.Contains("[REDACTED]", fieldMsg, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Toolkit_ErrorSerialization_ScrubsEmbeddedCredentialsFromExceptions()
    {
        var fs = new Mock<IHonuaFeatureServerClient>();
        fs.Setup(c => c.GetLayerInfoAsync("parcels", 1, It.IsAny<CancellationToken>()))
            .ThrowsAsync(new HttpRequestException(
                "GET https://user:pw@gis.example.com/layer?access_token=tok123 failed with Bearer eyJsecretToken99"));

        var toolkit = new HonuaAgentToolkit(new HonuaAgentClients
        {
            TargetOrigin = new Uri("https://gis.example.com"),
            FeatureServerClient = fs.Object,
        });

        var result = await toolkit.InvokeAsync("honua_describe_layer", ParseArgs("""{"service_id":"parcels","layer_id":1}"""));

        Assert.False(result.Ok);
        var msg = result.Error!.Message;
        Assert.DoesNotContain("user:pw", msg, StringComparison.Ordinal);
        Assert.DoesNotContain("tok123", msg, StringComparison.Ordinal);
        Assert.DoesNotContain("eyJsecretToken99", msg, StringComparison.Ordinal);
        Assert.Contains("[REDACTED]", msg, StringComparison.Ordinal);
    }

    private static Dictionary<string, JsonElement> ParseArgs(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var map = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
        foreach (var prop in doc.RootElement.EnumerateObject())
        {
            map[prop.Name] = prop.Value.Clone();
        }

        return map;
    }
}
