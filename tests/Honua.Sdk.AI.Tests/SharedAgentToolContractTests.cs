// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Honua.Sdk.Abstractions.Scenes;
using Honua.Sdk.AI.Mcp;
using Honua.Sdk.AI.Safety;
using Honua.Sdk.AI.Tools;
using Honua.Sdk.GeoServices.FeatureServer;
using Honua.Sdk.GeoServices.FeatureServer.Models;
using Microsoft.Extensions.AI;
using Moq;
using Xunit;

namespace Honua.Sdk.AI.Tests;

public sealed class SharedAgentToolContractTests
{
    private static readonly string FixtureFolder = Path.Join(AppContext.BaseDirectory, "Fixtures", "sdk-contract");

    private static readonly JsonElement Contract =
        JsonElement.Parse(File.ReadAllBytes(Path.Join(FixtureFolder, "behavior.v1.json"))).GetProperty("agentTools");

    public static TheoryData<int> RefusedCases => Indexes(Contract.GetProperty("arguments").GetProperty("refused"));

    public static TheoryData<int> LimitCases => Indexes(Contract.GetProperty("limits").GetProperty("cases"));

    public static TheoryData<int> HintCases => Indexes(Contract.GetProperty("hints"));

    public static TheoryData<int> AvailabilityCases => Indexes(Contract.GetProperty("availability"));

    [Fact]
    public void Fixture_MatchesItsDigest()
    {
        var recorded = File.ReadAllText(Path.Join(FixtureFolder, "behavior.v1.sha256")).Split(' ')[0];

        Assert.Equal(recorded, Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(Path.Join(FixtureFolder, "behavior.v1.json")))));
    }

    [Fact]
    public async Task DataColumnsAndValues_AreReturnedUnchanged()
    {
        var row = Contract.GetProperty("data").GetProperty("row");

        var local = await QueryAsync(FeatureClient([row]).Object, ValidArguments, new HonuaAgentSafetyPolicy());
        var bridged = await InvokeBridgedAsync(new McpCallToolResult { StructuredContent = row }, """{"readOnlyHint":true}""");

        Assert.True(JsonElement.DeepEquals(row, local.GetProperty("data").GetProperty("features")[0].GetProperty("attributes")));
        Assert.True(JsonElement.DeepEquals(row, bridged.GetProperty("structuredContent")));
    }

    [Theory]
    [MemberData(nameof(RefusedCases))]
    public async Task UnknownOrMistypedArguments_AreRefusedBeforeARequest(int index)
    {
        var refused = Contract.GetProperty("arguments").GetProperty("refused")[index];
        var client = FeatureClient([]);

        var result = await QueryAsync(client.Object, refused.GetProperty("arguments"), new HonuaAgentSafetyPolicy());

        Assert.False(result.GetProperty("ok").GetBoolean());
        var error = result.GetProperty("error");
        Assert.Equal(Contract.GetProperty("arguments").GetProperty("errorCode").GetString(), error.GetProperty("code").GetString());
        Assert.Contains($"'{refused.GetProperty("names").GetString()}'", error.GetProperty("message").GetString(), StringComparison.Ordinal);
        client.VerifyNoOtherCalls();
    }

    [Theory]
    [MemberData(nameof(LimitCases))]
    public async Task ShortenedResult_SaysSo(int index)
    {
        var limits = Contract.GetProperty("limits");
        var expected = limits.GetProperty("cases")[index];
        var arguments = JsonSerializer.SerializeToElement(new Dictionary<string, object?>
        {
            ["service_id"] = "parks",
            ["layer_id"] = 0,
            ["limit"] = expected.GetProperty("requested"),
        });
        var rows = Enumerable.Repeat(Contract.GetProperty("data").GetProperty("row"), expected.GetProperty("returned").GetInt32()).ToArray();
        var client = FeatureClient(rows, expected.GetProperty("moreExist").GetBoolean());

        var result = await QueryAsync(
            client.Object, arguments, new HonuaAgentSafetyPolicy { MaxFeatures = limits.GetProperty("maximum").GetInt32() });

        var metadata = result.GetProperty("metadata");
        Assert.Equal(expected.GetProperty("truncated").GetBoolean(), metadata.TryGetProperty("truncated", out var truncated) && truncated.GetBoolean());
        Assert.Equal(
            expected.GetProperty("appliedLimit").ToString(),
            metadata.TryGetProperty("appliedLimit", out var applied) ? applied.ToString() : string.Empty);
    }

    [Theory]
    [MemberData(nameof(HintCases))]
    public async Task ToolHints_ReachTheHostAndDecideWhetherApprovalIsNeeded(int index)
    {
        var expected = Contract.GetProperty("hints")[index];
        var annotations = expected.GetProperty("annotations");
        var client = BridgedClient(new McpCallToolResult());
        var function = client.Object.ToAIFunction(BridgedTool(annotations.ValueKind == JsonValueKind.Null ? null : annotations));

        Assert.Equal(expected.GetProperty("readOnly").GetBoolean(), function.AdditionalProperties["readOnlyHint"]);
        Assert.Equal(expected.GetProperty("destructive").GetBoolean(), function.AdditionalProperties["destructiveHint"]);
        if (expected.GetProperty("needsApproval").GetBoolean())
        {
            var refused = await Assert.ThrowsAsync<HonuaAgentSafetyViolation>(() => function.InvokeAsync([]).AsTask());
            Assert.Equal(HonuaSafetyViolationCode.MutationDisabled, refused.ViolationCode);
            client.VerifyNoOtherCalls();
        }
        else
        {
            await function.InvokeAsync([]);
            client.Verify(c => c.CallToolAsync("parks", It.IsAny<JsonElement?>(), It.IsAny<CancellationToken>()), Times.Once);
        }
    }

    [Fact]
    public async Task Adapter_OnlyNarrowsTheScopeAndKeepsTheRegistry()
    {
        var scope = Contract.GetProperty("scope");
        var defaults = HonuaAgentToolRegistry.CreateDefault();
        var registry = new HonuaAgentToolRegistry(Names(scope.GetProperty("registered")).Select(defaults.Get));
        var specs = registry.ListTools();
        var client = FeatureClient([]);
        var toolkit = new HonuaAgentToolkit(
            new HonuaAgentClients { TargetOrigin = new Uri("https://gis.example.com"), FeatureServerClient = client.Object },
            new HonuaAgentToolkitOptions
            {
                Registry = registry,
                Policy = new HonuaAgentSafetyPolicy { AllowedTools = Names(scope.GetProperty("allowed")).ToHashSet() },
            });

        var functions = toolkit.GetAIFunctions();
        var refused = await toolkit.InvokeAsync(scope.GetProperty("refused").GetString()!, ToDictionary(ValidArguments));
        var narrowed = Assert.Single(functions).WithSafetyPolicy(new HonuaAgentSafetyPolicy { DeniedTools = Names(scope.GetProperty("allowed")).ToHashSet() });

        Assert.Equal(Names(scope.GetProperty("allowed")), functions.Select(function => function.Name));
        Assert.Equal(scope.GetProperty("errorCode").GetString(), refused.Error!.Code);
        var denied = await Assert.ThrowsAsync<HonuaAgentSafetyViolation>(() => narrowed.InvokeAsync([]).AsTask());
        Assert.Equal(HonuaSafetyViolationCode.ToolDenied, denied.ViolationCode);
        Assert.Equal(specs, registry.ListTools());
        client.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task FailedCall_IsAnOuterFailureWithTheServerExplanation()
    {
        var failure = Contract.GetProperty("failure");
        var serverText = failure.GetProperty("serverText").GetString()!;
        var envelope = JsonSerializer.Serialize(new { error = new { code = 400, message = "Unable to complete operation.", details = new[] { serverText } } });
        using var http = new HttpClient(new McpTestHttpHandler(_ => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(envelope, Encoding.UTF8, "application/json"),
        })))
        {
            BaseAddress = new Uri("https://gis.example.com"),
        };

        var local = await QueryAsync(new HonuaFeatureServerClient(http), ValidArguments, new HonuaAgentSafetyPolicy());
        var bridged = await InvokeBridgedAsync(
            new McpCallToolResult { IsError = true, Content = [new McpContentBlock { Type = "text", Text = serverText }] },
            """{"readOnlyHint":true}""");

        Assert.False(local.GetProperty("ok").GetBoolean());
        Assert.True(bridged.GetProperty("isError").GetBoolean());
        Assert.All(
            [local.GetProperty("error").GetProperty("message").GetString()!, bridged.GetProperty("content")[0].GetProperty("text").GetString()!],
            text =>
            {
                Assert.Contains(failure.GetProperty("keeps").GetString()!, text, StringComparison.Ordinal);
                Assert.DoesNotContain(failure.GetProperty("removes").GetString()!, text, StringComparison.Ordinal);
            });
    }

    [Theory]
    [MemberData(nameof(AvailabilityCases))]
    public void OnlyToolsThatCanRun_AreListed(int index)
    {
        var expected = Contract.GetProperty("availability")[index];
        var clients = expected.GetProperty("client").GetString() switch
        {
            null => new HonuaAgentClients(),
            "features" => new HonuaAgentClients { FeatureServerClient = Mock.Of<IHonuaFeatureServerClient>() },
            "scenes" => new HonuaAgentClients { SceneClient = Mock.Of<IHonuaSceneClient>() },
            var unknown => throw new InvalidOperationException($"No client is defined for {unknown}."),
        };

        var listed = new HonuaAgentToolkit(clients with { TargetOrigin = new Uri("https://gis.example.com") })
            .GetAIFunctions().Select(function => function.Name).ToArray();

        Assert.Subset(listed.ToHashSet(), Names(expected.GetProperty("lists")).ToHashSet());
        Assert.Empty(listed.Intersect(Names(expected.GetProperty("omits"))));
    }

    private static JsonElement ValidArguments => Contract.GetProperty("arguments").GetProperty("valid");

    private static TheoryData<int> Indexes(JsonElement cases) => [.. Enumerable.Range(0, cases.GetArrayLength())];

    private static string[] Names(JsonElement names) => names.EnumerateArray().Select(name => name.GetString()!).ToArray();

    private static Dictionary<string, JsonElement> ToDictionary(JsonElement value) => value.Deserialize<Dictionary<string, JsonElement>>()!;

    private static Mock<IHonuaFeatureServerClient> FeatureClient(JsonElement[] rows, bool moreExist = false)
    {
        var client = new Mock<IHonuaFeatureServerClient>();
        client.Setup(c => c.QueryAsync("parks", 0, It.IsAny<FeatureServerQueryParams>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new FeatureServerQueryResponse
            {
                ExceededTransferLimit = moreExist,
                Features = rows.Select(row => new FeatureServerFeature { Attributes = ToDictionary(row) }).ToArray(),
            });
        return client;
    }

    private static async Task<JsonElement> QueryAsync(IHonuaFeatureServerClient client, JsonElement arguments, HonuaAgentSafetyPolicy policy)
    {
        var toolkit = new HonuaAgentToolkit(
            new HonuaAgentClients { TargetOrigin = new Uri("https://gis.example.com"), FeatureServerClient = client },
            new HonuaAgentToolkitOptions { Policy = policy });
        var tool = Contract.GetProperty("arguments").GetProperty("tool").GetString()!;
        return (await toolkit.InvokeAsync(tool, ToDictionary(arguments))).ToJsonElement();
    }

    private static McpToolDefinition BridgedTool(JsonElement? annotations) => new() { Name = "parks", Annotations = annotations };

    private static Mock<IHonuaMcpClient> BridgedClient(McpCallToolResult result)
    {
        var client = new Mock<IHonuaMcpClient>();
        client.Setup(c => c.CallToolAsync("parks", It.IsAny<JsonElement?>(), It.IsAny<CancellationToken>())).ReturnsAsync(result);
        return client;
    }

    private static async Task<JsonElement> InvokeBridgedAsync(McpCallToolResult result, string annotations)
        => Assert.IsType<JsonElement>(
            await BridgedClient(result).Object.ToAIFunction(BridgedTool(JsonElement.Parse(annotations))).InvokeAsync([]));
}
