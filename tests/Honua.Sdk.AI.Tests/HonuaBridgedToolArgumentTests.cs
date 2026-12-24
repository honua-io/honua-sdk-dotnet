// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Text.Json;
using Honua.Sdk.AI.Mcp;
using Honua.Sdk.AI.Safety;
using Honua.Sdk.Processes;
using Microsoft.Extensions.AI;
using Moq;
using Xunit;

namespace Honua.Sdk.AI.Tests;

public sealed class HonuaBridgedToolArgumentTests
{
    private static readonly Uri Origin = new("https://gis.example.com");

    [Theory]
    [InlineData("""{"collecton":"parcels"}""", "collecton")]
    [InlineData("{}", "collection")]
    [InlineData("""{"collection":7}""", "collection")]
    [InlineData("""{"collection":"parcels","status":"unknown"}""", "status")]
    public async Task BridgedToolArguments_AreCheckedAgainstTheServerSchema(string arguments, string named)
    {
        var client = new Mock<IHonuaMcpClient>(MockBehavior.Strict);
        var function = client.Object.ToAIFunction(BridgedTool("""
            {"type":"object","required":["collection"],"properties":{"collection":{"type":"string"},"status":{"enum":["open","closed"]}}}
            """));

        var violation = await Assert.ThrowsAsync<HonuaAgentSafetyViolation>(() => function.InvokeAsync(ToArguments(arguments)).AsTask());

        Assert.Equal(HonuaSafetyViolationCode.InvalidArgument, violation.ViolationCode);
        Assert.Contains($"'{named}'", violation.Message, StringComparison.Ordinal);
        client.VerifyNoOtherCalls();
    }

    [Theory]
    [InlineData("""{"type":"object","properties":{"limit":{"type":"integer"}},"additionalProperties":true}""")]
    [InlineData("""{"type":"object","properties":{"limit":{"type":"integer"}},"additionalProperties":{"type":"string"}}""")]
    [InlineData("""{"type":"object","properties":{"limit":{"type":"integer"}},"patternProperties":{"^z":{}}}""")]
    [InlineData("""{"type":"object","properties":{"limit":{"type":"integer"}},"anyOf":[{"required":["zone"]}]}""")]
    [InlineData("""{"type":"object"}""")]
    public async Task BridgedTool_WithAnOpenSchema_AcceptsOtherArguments(string schema)
    {
        var client = new Mock<IHonuaMcpClient>();
        client.Setup(c => c.CallToolAsync("parcels", It.IsAny<JsonElement?>(), It.IsAny<CancellationToken>())).ReturnsAsync(new McpCallToolResult());

        await client.Object.ToAIFunction(BridgedTool(schema)).InvokeAsync(ToArguments("""{"zone":"R1"}"""));

        client.Verify(c => c.CallToolAsync("parcels", It.IsAny<JsonElement?>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task BridgedTool_WithALoweredLimit_SaysWhichLimitWasApplied()
    {
        var client = new Mock<IHonuaMcpClient>();
        client.Setup(c => c.CallToolAsync("parcels", It.IsAny<JsonElement?>(), It.IsAny<CancellationToken>())).ReturnsAsync(new McpCallToolResult());
        var function = client.Object.ToAIFunction(BridgedTool("""{"type":"object"}"""), Limited);

        var lowered = Assert.IsType<JsonElement>(await function.InvokeAsync(ToArguments("""{"limit":500}""")));
        var kept = Assert.IsType<JsonElement>(await function.InvokeAsync(ToArguments("""{"limit":50}""")));

        Assert.True(lowered.GetProperty("_meta").GetProperty("truncated").GetBoolean());
        Assert.Equal(50, lowered.GetProperty("_meta").GetProperty("appliedLimit").GetInt32());
        Assert.False(kept.TryGetProperty("_meta", out _));
    }

    [Fact]
    public async Task InvalidBridgedWrite_IsRefusedBeforeApprovalIsAskedFor()
    {
        var approvals = 0;
        var client = new Mock<IHonuaMcpClient>(MockBehavior.Strict);
        var write = BridgedTool("""{"type":"object","required":["id"],"properties":{"id":{"type":"string"},"limit":{"type":"integer"}}}""") with { Annotations = null };
        var function = client.Object.ToAIFunction(write, new HonuaAgentSafetyPolicy
        {
            AllowMutations = true,
            ConfirmationHandler = (_, _) =>
            {
                approvals++;
                return ValueTask.FromResult(true);
            },
        });

        var violation = await Assert.ThrowsAsync<HonuaAgentSafetyViolation>(() => function.InvokeAsync(ToArguments("""{"idd":"1","limit":"2"}""")).AsTask());

        Assert.All(["'id'", "'idd'", "'limit'"], name => Assert.Contains(name, violation.Message, StringComparison.Ordinal));
        Assert.Equal(0, approvals);
    }

    [Fact]
    public async Task ConfirmationTokenOfABridgedWrite_IsReadByThePolicyAndNotSent()
    {
        JsonElement? sent = null;
        var client = new Mock<IHonuaMcpClient>();
        client.Setup(c => c.CallToolAsync("parcels", It.IsAny<JsonElement?>(), It.IsAny<CancellationToken>()))
            .Callback((string _, JsonElement? arguments, CancellationToken _) => sent = arguments)
            .ReturnsAsync(new McpCallToolResult());
        var write = BridgedTool("""{"type":"object","properties":{"id":{"type":"string"}},"additionalProperties":false}""") with { Annotations = null };
        var function = client.Object.ToAIFunction(write, new HonuaAgentSafetyPolicy
        {
            AllowMutations = true,
            ConfirmationHandler = (request, _) => ValueTask.FromResult(request.ConfirmationToken == "approved"),
        });

        await function.InvokeAsync(ToArguments("""{"id":"1","confirmation_token":"approved"}"""));

        Assert.Equal("""{"id":"1"}""", sent?.GetRawText());
    }

    [Theory]
    [InlineData("""{"filter":null}""")]
    [InlineData("""{"filter":"a","options":{"note":null}}""")]
    [InlineData("""{"filter":"a","choice":null}""")]
    public async Task NullIsAccepted_WhereTheSchemaAllowsItOrTheArgumentIsOptional(string arguments)
    {
        var client = new Mock<IHonuaMcpClient>();
        client.Setup(c => c.CallToolAsync("parcels", It.IsAny<JsonElement?>(), It.IsAny<CancellationToken>())).ReturnsAsync(new McpCallToolResult());
        var function = client.Object.ToAIFunction(BridgedTool("""
            {"type":"object","required":["filter"],"properties":{
              "filter":{"type":["string","null"]},
              "choice":{"type":"string"},
              "options":{"type":"object","required":["note"],"properties":{"note":{"type":["string","null"]},"depth":{"type":"integer"}}}}}
            """));

        await function.InvokeAsync(ToArguments(arguments));

        client.Verify(c => c.CallToolAsync("parcels", It.IsAny<JsonElement?>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Theory]
    [InlineData("""{"options":{"note":null,"depth":1}}""", "'options.note'")]
    [InlineData("""{"options":{"note":"a","depth":1.5}}""", "'options.depth'")]
    public async Task NestedArguments_FollowTheSameRules(string arguments, string named)
    {
        var client = new Mock<IHonuaMcpClient>(MockBehavior.Strict);
        var function = client.Object.ToAIFunction(BridgedTool("""
            {"type":"object","properties":{"options":{"type":"object","required":["note"],"properties":{"note":{"type":"string"},"depth":{"type":"integer"}}}}}
            """));

        var violation = await Assert.ThrowsAsync<HonuaAgentSafetyViolation>(() => function.InvokeAsync(ToArguments(arguments)).AsTask());

        Assert.Contains($"{named} ", violation.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task OptionalNestedNull_MeansNotGiven()
    {
        var client = new Mock<IHonuaMcpClient>();
        client.Setup(c => c.CallToolAsync("parcels", It.IsAny<JsonElement?>(), It.IsAny<CancellationToken>())).ReturnsAsync(new McpCallToolResult());
        var function = client.Object.ToAIFunction(BridgedTool("""
            {"type":"object","properties":{"options":{"type":"object","properties":{"depth":{"type":"integer"}}}}}
            """));

        await function.InvokeAsync(ToArguments("""{"options":{"depth":null}}"""));

        client.Verify(c => c.CallToolAsync("parcels", It.IsAny<JsonElement?>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    public static TheoryData<object> SmallAndUnsignedNumbers => [(sbyte)5, (byte)5, (short)5, (ushort)5, 5u, 5ul];

    [Theory]
    [InlineData("""{"type":["string","null"]}""", true)]
    [InlineData("""{"anyOf":[{"type":"string"},{"type":"null"}]}""", true)]
    [InlineData("""{"enum":["open",null]}""", true)]
    [InlineData("""{"enum":["open"]}""", false)]
    [InlineData("""{"type":"string"}""", false)]
    public async Task NullForARequiredArgument_IsAcceptedWhenItsSchemaAllowsNull(string argumentSchema, bool accepted)
    {
        var client = new Mock<IHonuaMcpClient>();
        client.Setup(c => c.CallToolAsync("parcels", It.IsAny<JsonElement?>(), It.IsAny<CancellationToken>())).ReturnsAsync(new McpCallToolResult());
        var function = client.Object.ToAIFunction(BridgedTool(
            "{\"type\":\"object\",\"required\":[\"choice\"],\"properties\":{\"choice\":" + argumentSchema + "}}"));

        var failure = await Record.ExceptionAsync(() => function.InvokeAsync(ToArguments("""{"choice":null}""")).AsTask());

        Assert.Equal(accepted, failure is null);
    }

    [Fact]
    public async Task RepeatedMember_IsCheckedByItsLastValue()
    {
        var function = new Mock<IHonuaMcpClient>(MockBehavior.Strict).Object.ToAIFunction(BridgedTool("""
            {"type":"object","properties":{"options":{"type":"object","properties":{"depth":{"type":"integer"}}}}}
            """));

        await Assert.ThrowsAsync<HonuaAgentSafetyViolation>(
            () => function.InvokeAsync(ToArguments("""{"options":{"depth":1,"depth":"bad"}}""")).AsTask());
    }

    [Fact]
    public async Task ToolThatThePolicyRefuses_IsRefusedBeforeItsArgumentsAreChecked()
    {
        var bridged = BridgedTool("""{"type":"object","required":["id"],"properties":{"id":{"type":"string"}}}""");
        var client = Mock.Of<IHonuaMcpClient>();
        var denied = client.ToAIFunction(bridged, new HonuaAgentSafetyPolicy { DeniedTools = new HashSet<string> { "parcels" } });
        var write = client.ToAIFunction(bridged with { Annotations = null });
        var toolkit = new HonuaAgentToolkit(new HonuaAgentClients { TargetOrigin = Origin, ProcessesClient = Mock.Of<IHonuaProcessesClient>() });

        var deniedCall = await Assert.ThrowsAsync<HonuaAgentSafetyViolation>(() => denied.InvokeAsync([]).AsTask());
        var writeCall = await Assert.ThrowsAsync<HonuaAgentSafetyViolation>(() => write.InvokeAsync([]).AsTask());
        var localWrite = await toolkit.InvokeAsync("honua_gp_execute");

        Assert.Equal(HonuaSafetyViolationCode.ToolDenied, deniedCall.ViolationCode);
        Assert.Equal(HonuaSafetyViolationCode.MutationDisabled, writeCall.ViolationCode);
        Assert.Equal("agent.safety.mutation_disabled", localWrite.Error!.Code);
    }

    [Theory]
    [MemberData(nameof(SmallAndUnsignedNumbers))]
    public async Task EveryIntegerTypeOfTheHost_IsSentAsANumber(object limit)
    {
        JsonElement? sent = null;
        var client = new Mock<IHonuaMcpClient>();
        client.Setup(c => c.CallToolAsync("parcels", It.IsAny<JsonElement?>(), It.IsAny<CancellationToken>()))
            .Callback((string _, JsonElement? arguments, CancellationToken _) => sent = arguments)
            .ReturnsAsync(new McpCallToolResult());
        var function = client.Object.ToAIFunction(BridgedTool("""{"type":"object","properties":{"limit":{"type":"integer"}}}"""));

        await function.InvokeAsync(new AIFunctionArguments { ["limit"] = limit });

        Assert.Equal("""{"limit":5}""", sent?.GetRawText());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task LoweredLimit_IsReportedOnlyWhenTheBridgedCallSucceeds(bool failed)
    {
        var client = new Mock<IHonuaMcpClient>();
        client.Setup(c => c.CallToolAsync("parcels", It.IsAny<JsonElement?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new McpCallToolResult { IsError = failed });
        var function = client.Object.ToAIFunction(BridgedTool("""{"type":"object","properties":{"limit":{"type":"integer"}}}"""), Limited);

        var result = Assert.IsType<JsonElement>(await function.InvokeAsync(ToArguments("""{"limit":500}""")));

        Assert.Equal(!failed, result.TryGetProperty("_meta", out var metadata) && metadata.TryGetProperty("truncated", out _));
    }

    private static HonuaAgentSafetyPolicy Limited => new() { MaxFeatures = 50 };

    private static McpToolDefinition BridgedTool(string schema) => new()
    {
        Name = "parcels",
        InputSchema = JsonElement.Parse(schema),
        Annotations = JsonElement.Parse("""{"readOnlyHint":true}"""),
    };

    private static AIFunctionArguments ToArguments(string json)
        => new(JsonSerializer.Deserialize<Dictionary<string, object?>>(json)!);
}
