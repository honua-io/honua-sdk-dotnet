// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;
using Honua.Sdk.Abstractions;
using Honua.Sdk.AI.Mcp;
using Honua.Sdk.AI.Safety;
using Microsoft.Extensions.AI;
using Moq;
using Xunit;

namespace Honua.Sdk.AI.Tests;

public sealed class HonuaMcpToolSafetyTests
{
    private const string ReadOnlyAnnotations = """{"title":"List maps","readOnlyHint":true}""";

    [Theory]
    [InlineData("""{"readOnlyHint":false,"destructiveHint":true}""")]
    [InlineData("""{"readOnlyHint":false,"destructiveHint":false}""")]
    [InlineData("""{"readOnlyHint":true,"destructiveHint":true}""")]
    [InlineData("""{"readOnlyHint":"true"}""")]
    [InlineData("{}")]
    [InlineData(null)]
    public async Task BridgedWriteTool_IsRefusedByDefault(string? annotations)
    {
        using var server = new McpToolServer(annotations);

        var function = Assert.Single(await server.Client.AsAIFunctionsAsync());
        var violation = await Assert.ThrowsAsync<HonuaAgentSafetyViolation>(
            () => function.InvokeAsync(new AIFunctionArguments()).AsTask());

        Assert.Equal(HonuaSafetyViolationCode.MutationDisabled, violation.ViolationCode);
        Assert.Empty(server.ToolCallArguments);
    }

    [Fact]
    public async Task BridgedReadTool_RunsByDefault()
    {
        using var server = new McpToolServer(ReadOnlyAnnotations);

        var function = Assert.Single(await server.Client.AsAIFunctionsAsync());
        await function.InvokeAsync(new AIFunctionArguments { ["collection"] = "parcels" });

        Assert.Equal("""{"collection":"parcels"}""", Assert.Single(server.ToolCallArguments));
    }

    [Theory]
    [InlineData(ReadOnlyAnnotations, true, false)]
    [InlineData("""{"readOnlyHint":false,"destructiveHint":true}""", false, true)]
    [InlineData("""{"destructiveHint":false}""", false, false)]
    [InlineData(null, false, true)]
    public async Task BridgedTool_CarriesTheServerHints(string? annotations, bool readOnly, bool destructive)
    {
        using var server = new McpToolServer(annotations);

        var function = Assert.Single(await server.Client.AsAIFunctionsAsync());

        Assert.Equal("Maps", function.AdditionalProperties["title"]);
        Assert.Equal(readOnly, function.AdditionalProperties["readOnlyHint"]);
        Assert.Equal(destructive, function.AdditionalProperties["destructiveHint"]);
    }

    [Fact]
    public async Task BridgedWriteTool_RunsOnlyAfterTheApprovalHandlerAgrees()
    {
        using var server = new McpToolServer("""{"destructiveHint":true}""");
        var approvals = new Queue<bool>([false, true]);
        var requests = new List<HonuaConfirmationRequest>();
        var policy = new HonuaAgentSafetyPolicy
        {
            AllowMutations = true,
            ConfirmationHandler = (request, _) =>
            {
                requests.Add(request);
                return ValueTask.FromResult(approvals.Dequeue());
            },
        };
        var function = Assert.Single(await server.Client.AsAIFunctionsAsync(policy));
        var arguments = new AIFunctionArguments { ["map"] = "parcels" };

        var violation = await Assert.ThrowsAsync<HonuaAgentSafetyViolation>(() => function.InvokeAsync(arguments).AsTask());
        Assert.Equal(HonuaSafetyViolationCode.ConfirmationRejected, violation.ViolationCode);
        Assert.Empty(server.ToolCallArguments);

        await function.InvokeAsync(arguments);

        Assert.Equal("""{"map":"parcels"}""", Assert.Single(server.ToolCallArguments));
        Assert.All(requests, request => Assert.Equal("maps", request.ToolName));
        Assert.Equal("parcels", requests[0].Arguments["map"].GetString());
    }

    [Fact]
    public async Task BridgedWriteTool_WithoutAnApprovalHandler_IsRefused()
    {
        using var server = new McpToolServer(annotations: null);

        var function = Assert.Single(await server.Client.AsAIFunctionsAsync(new HonuaAgentSafetyPolicy { AllowMutations = true }));
        var violation = await Assert.ThrowsAsync<HonuaAgentSafetyViolation>(
            () => function.InvokeAsync(new AIFunctionArguments()).AsTask());

        Assert.Equal(HonuaSafetyViolationCode.ConfirmationRequired, violation.ViolationCode);
        Assert.Empty(server.ToolCallArguments);
    }

    [Fact]
    public async Task BridgedTool_FollowsToolListsAndLimits()
    {
        using var server = new McpToolServer(ReadOnlyAnnotations);
        var tool = Assert.Single((await server.Client.ListToolsAsync()).Tools);
        var denied = server.Client.ToAIFunction(tool, new HonuaAgentSafetyPolicy { DeniedTools = new HashSet<string> { "maps" } });
        var limited = server.Client.ToAIFunction(tool, new HonuaAgentSafetyPolicy { MaxFeatures = 25 });
        var budgeted = server.Client.ToAIFunction(tool, new HonuaAgentSafetyPolicy { MaxResponseBytes = 8 });

        var violation = await Assert.ThrowsAsync<HonuaAgentSafetyViolation>(() => denied.InvokeAsync([]).AsTask());
        Assert.Equal(HonuaSafetyViolationCode.ToolDenied, violation.ViolationCode);
        Assert.Empty(server.ToolCallArguments);

        await limited.InvokeAsync(new AIFunctionArguments { ["limit"] = 100 });
        Assert.Equal("""{"limit":25}""", Assert.Single(server.ToolCallArguments));

        violation = await Assert.ThrowsAsync<HonuaAgentSafetyViolation>(() => budgeted.InvokeAsync([]).AsTask());
        Assert.Equal(HonuaSafetyViolationCode.ResponseTooLarge, violation.ViolationCode);
    }

    [Fact]
    public async Task ToolListOfManyPages_IsReadToTheEnd()
    {
        const int pageCount = 60;
        var client = new Mock<IHonuaMcpClient>();
        client.Setup(c => c.ListToolsAsync(It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((string? cursor, CancellationToken _) =>
            {
                var page = cursor is null ? 1 : int.Parse(cursor, CultureInfo.InvariantCulture);
                return new McpListToolsResult
                {
                    Tools = [new McpToolDefinition { Name = $"tool_{page}" }],
                    NextCursor = page < pageCount ? $"{page + 1}" : null,
                };
            });

        var functions = await client.Object.AsAIFunctionsAsync();

        Assert.Equal(Enumerable.Range(1, pageCount).Select(page => $"tool_{page}"), functions.Select(function => function.Name));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ToolListWithoutAnEnd_IsAnErrorAndNotAPartialList(bool repeatsTheCursor)
    {
        var requests = 0;
        var client = new Mock<IHonuaMcpClient>();
        client.Setup(c => c.ListToolsAsync(It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => new McpListToolsResult { NextCursor = repeatsTheCursor ? "again" : $"{++requests}" });

        var error = await Assert.ThrowsAsync<HonuaMcpException>(() => client.Object.AsAIFunctionsAsync());

        Assert.Contains("tools/list", error.Message, StringComparison.Ordinal);
        Assert.Contains("incomplete", error.Message, StringComparison.Ordinal);
        Assert.Equal(HonuaFailureKind.InvalidResponse, error.FailureKind);
    }

    [Fact]
    public async Task WithSafetyPolicy_GuardsAnyFunction()
    {
        var calls = 0;
        var write = AIFunctionFactory.Create(() => ++calls, "delete_everything");
        var read = AIFunctionFactory.Create((int value) => value + 1, new AIFunctionFactoryOptions
        {
            Name = "increment",
            AdditionalProperties = new Dictionary<string, object?> { ["readOnlyHint"] = true },
        });

        await Assert.ThrowsAsync<HonuaAgentSafetyViolation>(() => write.WithSafetyPolicy().InvokeAsync([]).AsTask());
        var result = Assert.IsType<JsonElement>(
            await read.WithSafetyPolicy().InvokeAsync(new AIFunctionArguments { ["value"] = 1 }));

        Assert.Equal(0, calls);
        Assert.Equal(2, result.GetInt32());
    }

    [Fact]
    public async Task WithSafetyPolicy_ForwardsUnchangedArgumentsAsTheCallerPassedThem()
    {
        var function = new RecordingFunction(result: null);
        var bytes = new byte[] { 1, 2 };
        var instant = new DateTimeOffset(2026, 12, 22, 8, 0, 0, TimeSpan.Zero);

        await function.WithSafetyPolicy(new HonuaAgentSafetyPolicy { MaxFeatures = 25 }).InvokeAsync(
            new AIFunctionArguments { ["payload"] = bytes, ["at"] = instant, ["limit"] = 5000 });

        Assert.Same(bytes, function.ReceivedArguments!["payload"]);
        Assert.Equal(instant, function.ReceivedArguments["at"]);
        Assert.Equal(25, Assert.IsType<JsonElement>(function.ReceivedArguments["limit"]).GetInt32());
    }

    [Fact]
    public async Task WithSafetyPolicy_LimitsTheSizeOfAnyResult()
    {
        var guarded = new RecordingFunction(result: "more than eight bytes")
            .WithSafetyPolicy(new HonuaAgentSafetyPolicy { MaxResponseBytes = 8 });

        var violation = await Assert.ThrowsAsync<HonuaAgentSafetyViolation>(() => guarded.InvokeAsync([]).AsTask());

        Assert.Equal(HonuaSafetyViolationCode.ResponseTooLarge, violation.ViolationCode);
    }

    [Theory]
    [InlineData("5000")]
    [InlineData("0")]
    [InlineData("2.5")]
    public async Task ApprovedWrite_RunsWithTheApprovedNumber(string number)
    {
        HonuaConfirmationRequest? approved = null;
        var write = new RecordingFunction(JsonElement.Parse("""{"ok":true}"""), readOnly: false);
        var policy = new HonuaAgentSafetyPolicy
        {
            MaxFeatures = 25,
            AllowMutations = true,
            ConfirmationHandler = (request, _) =>
            {
                approved = request;
                return ValueTask.FromResult(true);
            },
        };

        var result = await write.WithSafetyPolicy(policy).InvokeAsync(new AIFunctionArguments { ["limit"] = JsonElement.Parse(number) });

        Assert.Equal(number, approved!.Arguments["limit"].GetRawText());
        Assert.Equal(number, Assert.IsType<JsonElement>(write.ReceivedArguments!["limit"]).GetRawText());
        Assert.Equal("""{"ok":true}""", Assert.IsType<JsonElement>(result).GetRawText());
    }

    [Theory]
    [InlineData("""{"rows":"more than one hundred bytes ......................................................................"}""", false)]
    [InlineData("""{"isError":true,"rows":"more than one hundred bytes ......................................................"}""", true)]
    public async Task FinishedWriteWithALargeAnswer_IsNotReportedAsRefused(string answer, bool failed)
    {
        var policy = new HonuaAgentSafetyPolicy { MaxResponseBytes = 100, AllowMutations = true, RequireConfirmationForMutations = false };

        var result = Assert.IsType<JsonElement>(await new RecordingFunction(JsonElement.Parse(answer), readOnly: false).WithSafetyPolicy(policy).InvokeAsync([]));

        Assert.True(result.GetProperty("responseOmitted").GetBoolean());
        Assert.Equal(failed, result.TryGetProperty("isError", out _));
        Assert.Contains(failed ? "failed" : "Do not repeat", result.GetProperty("message").GetString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task WithSafetyPolicy_ReturnsAnyResultUnchanged()
    {
        var row = JsonElement.Parse("""{"name":"Parcels","url":"https://gis.example.com/tiles?token=abc123","password":"abc123"}""");
        foreach (var result in new object[] { row, "Bearer Avenue", new List<string> { "Parcels" } })
        {
            Assert.Equal(result, await new RecordingFunction(result).WithSafetyPolicy().InvokeAsync([]));
        }
    }

    private sealed class RecordingFunction(object? result, bool readOnly = true) : AIFunction
    {
        public override string Name => "record";

        public override IReadOnlyDictionary<string, object?> AdditionalProperties { get; }
            = new Dictionary<string, object?> { ["readOnlyHint"] = readOnly };

        public AIFunctionArguments? ReceivedArguments { get; private set; }

        protected override ValueTask<object?> InvokeCoreAsync(AIFunctionArguments arguments, CancellationToken cancellationToken)
        {
            ReceivedArguments = arguments;
            return ValueTask.FromResult(result);
        }
    }

    private sealed class McpToolServer : IDisposable
    {
        private readonly string _annotations;
        private readonly HttpClient _http;

        public McpToolServer(string? annotations)
        {
            _annotations = annotations is null ? string.Empty : $",\"annotations\":{annotations}";
            _http = new HttpClient(new McpTestHttpHandler(RespondAsync)) { BaseAddress = new Uri("https://honua.test") };
            Client = new HonuaMcpClient(_http);
        }

        public IHonuaMcpClient Client { get; }

        public List<string> ToolCallArguments { get; } = [];

        public void Dispose() => _http.Dispose();

        private async Task<HttpResponseMessage> RespondAsync(HttpRequestMessage request)
        {
            using var call = JsonDocument.Parse(await request.Content!.ReadAsStringAsync());
            var id = call.RootElement.GetProperty("id").GetInt64();
            if (call.RootElement.GetProperty("method").GetString() == "tools/list")
            {
                return Reply(id, $$"""{"tools":[{"name":"maps","title":"Maps"{{_annotations}}}]}""");
            }

            ToolCallArguments.Add(call.RootElement.GetProperty("params").GetProperty("arguments").GetRawText());
            return Reply(id, """{"content":[{"type":"text","text":"done"}],"isError":false}""");
        }

        private static HttpResponseMessage Reply(long id, string result) => new(HttpStatusCode.OK)
        {
            Content = new StringContent($$"""{"jsonrpc":"2.0","id":{{id}},"result":{{result}}}""", Encoding.UTF8, "application/json"),
        };
    }
}
