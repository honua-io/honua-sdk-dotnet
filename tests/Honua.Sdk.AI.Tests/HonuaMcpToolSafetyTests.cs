// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Net;
using System.Text;
using System.Text.Json;
using Honua.Sdk.AI.Mcp;
using Honua.Sdk.AI.Safety;
using Microsoft.Extensions.AI;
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
        var function = new RecordingReadFunction(result: null);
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
        var guarded = new RecordingReadFunction(result: "more than eight bytes")
            .WithSafetyPolicy(new HonuaAgentSafetyPolicy { MaxResponseBytes = 8 });

        var violation = await Assert.ThrowsAsync<HonuaAgentSafetyViolation>(() => guarded.InvokeAsync([]).AsTask());

        Assert.Equal(HonuaSafetyViolationCode.ResponseTooLarge, violation.ViolationCode);
    }

    [Fact]
    public async Task WithSafetyPolicy_RemovesCredentialsFromAnyResult()
    {
        var json = JsonElement.Parse("""{"name":"Parcels","url":"https://gis.example.com/tiles?token=abc123","password":"abc123"}""");
        foreach (var result in new object[] { json, "https://gis.example.com/tiles?token=abc123" })
        {
            var returned = await new RecordingReadFunction(result).WithSafetyPolicy().InvokeAsync([]);

            Assert.DoesNotContain("abc123", returned!.ToString(), StringComparison.Ordinal);
            Assert.Contains("gis.example.com", returned.ToString(), StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task WithSafetyPolicy_ReturnsAResultWithoutCredentialsUnchanged()
    {
        var result = new List<string> { "Parcels" };

        Assert.Same(result, await new RecordingReadFunction(result).WithSafetyPolicy().InvokeAsync([]));
    }

    private sealed class RecordingReadFunction(object? result) : AIFunction
    {
        public override string Name => "record";

        public override IReadOnlyDictionary<string, object?> AdditionalProperties { get; }
            = new Dictionary<string, object?> { ["readOnlyHint"] = true };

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
