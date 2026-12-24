// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Text.Json;
using Honua.Sdk.AI.Safety;
using Honua.Sdk.AI.Tools;
using Xunit;

namespace Honua.Sdk.AI.Tests;

public sealed class HonuaAgentSafetyPolicyTests
{
    private readonly HonuaAgentToolRegistry _registry = HonuaAgentToolRegistry.CreateDefault();

    [Fact]
    public async Task DefaultPolicy_IsReadOnlyAndRejectsMutatingTools()
    {
        var policy = new HonuaAgentSafetyPolicy();
        var gpExecute = _registry.Get("honua_gp_execute");
        var query = _registry.Get("honua_query_features");

        Assert.False(policy.AllowMutations);
        Assert.True(policy.IsToolPermitted(query));
        Assert.False(policy.IsToolPermitted(gpExecute));

        var ex = await Assert.ThrowsAsync<HonuaAgentSafetyViolation>(async () =>
            await policy.AuthorizeAsync(gpExecute, new Dictionary<string, JsonElement>()));
        Assert.Equal(HonuaSafetyViolationCode.MutationDisabled, ex.ViolationCode);
        Assert.Equal("agent.safety.mutation_disabled", ex.Code);
        Assert.NotNull(ex.FailureReceipt);
    }

    [Fact]
    public async Task AllowlistAndDenylist_EnforceToolVisibilityAndAuthorization()
    {
        var policy = new HonuaAgentSafetyPolicy
        {
            AllowedTools = new HashSet<string> { "honua_query_features", "honua_describe_layer" },
            DeniedTools = new HashSet<string> { "honua_describe_layer" },
        };

        var visible = _registry.ListTools(policy);
        Assert.Single(visible);
        Assert.Equal("honua_query_features", visible[0].Name);

        var deniedEx = await Assert.ThrowsAsync<HonuaAgentSafetyViolation>(async () =>
            await policy.AuthorizeAsync(_registry.Get("honua_describe_layer"), new Dictionary<string, JsonElement>()));
        Assert.Equal(HonuaSafetyViolationCode.ToolDenied, deniedEx.ViolationCode);

        var notAllowedEx = await Assert.ThrowsAsync<HonuaAgentSafetyViolation>(async () =>
            await policy.AuthorizeAsync(_registry.Get("honua_list_scenes"), new Dictionary<string, JsonElement>()));
        Assert.Equal(HonuaSafetyViolationCode.ToolNotAllowed, notAllowedEx.ViolationCode);
    }

    [Fact]
    public async Task AuthorizeAsync_ClampsLimitsAndRejectsNonPositiveValues()
    {
        var policy = new HonuaAgentSafetyPolicy { MaxFeatures = 50 };
        var spec = _registry.Get("honua_query_features");

        var clamped = await policy.AuthorizeAsync(spec, ParseArgs("""{"limit": 500, "service_id": "parcels"}"""));
        Assert.Equal(50, clamped["limit"].GetInt32());

        var badEx = await Assert.ThrowsAsync<HonuaAgentSafetyViolation>(async () =>
            await policy.AuthorizeAsync(spec, ParseArgs("""{"limit": 0}""")));
        Assert.Equal(HonuaSafetyViolationCode.InvalidArgument, badEx.ViolationCode);
    }

    [Fact]
    public async Task MutatingTools_RequireConfirmationDelegateOrTokenAndRedactSecrets()
    {
        var gpExecute = _registry.Get("honua_gp_execute");

        var missingConf = new HonuaAgentSafetyPolicy { AllowMutations = true };
        var reqEx = await Assert.ThrowsAsync<HonuaAgentSafetyViolation>(async () =>
            await missingConf.AuthorizeAsync(gpExecute, ParseArgs("""{"process_id":"geometry.buffer"}""")));
        Assert.Equal(HonuaSafetyViolationCode.ConfirmationRequired, reqEx.ViolationCode);

        HonuaConfirmationRequest? observed = null;
        var delegatePolicy = new HonuaAgentSafetyPolicy
        {
            AllowMutations = true,
            ConfirmationHandler = (req, _) =>
            {
                observed = req;
                return ValueTask.FromResult(true);
            },
        };
        await delegatePolicy.AuthorizeAsync(gpExecute, ParseArgs("""{"process_id":"geometry.buffer","api_key":"secret-value"}"""));
        Assert.NotNull(observed);
        Assert.Equal("[REDACTED]", observed!.Arguments["api_key"].GetString());

        var tokenPolicy = new HonuaAgentSafetyPolicy
        {
            AllowMutations = true,
            ConfirmationHandler = (request, _) => ValueTask.FromResult(request.ConfirmationToken == "approve-123"),
        };
        var rejectEx = await Assert.ThrowsAsync<HonuaAgentSafetyViolation>(async () =>
            await tokenPolicy.AuthorizeAsync(gpExecute, ParseArgs("""{"confirmation_token":"wrong"}""")));
        Assert.Equal(HonuaSafetyViolationCode.ConfirmationRejected, rejectEx.ViolationCode);

        var okArgs = await tokenPolicy.AuthorizeAsync(gpExecute, ParseArgs("""{"confirmation_token":"approve-123","process_id":"geometry.buffer"}"""));
        Assert.False(okArgs.ContainsKey("confirmation_token"));
    }

    [Fact]
    public async Task Approval_AppliesToOneCall()
    {
        var approvals = new Queue<bool>([true, false]);
        var asked = 0;
        var policy = new HonuaAgentSafetyPolicy
        {
            AllowMutations = true,
            ConfirmationHandler = (_, _) =>
            {
                asked++;
                return ValueTask.FromResult(approvals.Dequeue());
            },
        };
        var call = ParseArgs("""{"process_id":"geometry.buffer","confirmation_token":"approve-123"}""");
        var write = _registry.Get("honua_gp_execute");

        await policy.AuthorizeAsync(write, call);
        var repeated = await Assert.ThrowsAsync<HonuaAgentSafetyViolation>(async () => await policy.AuthorizeAsync(write, call));

        Assert.Equal((HonuaSafetyViolationCode.ConfirmationRejected, 2), (repeated.ViolationCode, asked));
    }

    [Fact]
    public void Policy_HoldsNoStandingApproval()
        => Assert.DoesNotContain(typeof(HonuaAgentSafetyPolicy).GetProperties(), property => property.PropertyType == typeof(string));

    [Fact]
    public async Task ConfirmationRequest_ShowsEveryArgumentWithSecretValuesMasked()
    {
        HonuaConfirmationRequest? observed = null;
        var policy = new HonuaAgentSafetyPolicy
        {
            AllowMutations = true,
            ConfirmationHandler = (request, _) =>
            {
                observed = request;
                return ValueTask.FromResult(true);
            },
        };

        var forwarded = await policy.AuthorizeAsync(_registry.Get("honua_gp_execute"), ParseArgs("""
            {
              "process_id": "geometry.buffer",
              "api_key": "k-1",
              "credentials": {"user": "u-1"},
              "inputs": {"webhook": {"authorization": "a-1", "retries": 3}, "targets": [{"password": 42, "layer": 7}]}
            }
            """));

        Assert.Equal(
            """{"process_id":"geometry.buffer","api_key":"[REDACTED]","credentials":"[REDACTED]","inputs":{"webhook":{"authorization":"[REDACTED]","retries":3},"targets":[{"password":"[REDACTED]","layer":7}]}}""",
            JsonSerializer.Serialize(observed!.Arguments));
        Assert.Equal("k-1", forwarded["api_key"].GetString());
    }

    [Theory]
    [InlineData("http://gis.example.com", HonuaSafetyViolationCode.SsrfBlocked)]
    [InlineData("https://user:pass@gis.example.com", HonuaSafetyViolationCode.SsrfBlocked)]
    [InlineData("https://127.0.0.1", HonuaSafetyViolationCode.SsrfBlocked)]
    [InlineData("https://169.254.169.254/latest/meta-data", HonuaSafetyViolationCode.SsrfBlocked)]
    [InlineData("https://10.0.0.5", HonuaSafetyViolationCode.SsrfBlocked)]
    [InlineData("https://[::ffff:127.0.0.1]", HonuaSafetyViolationCode.SsrfBlocked)]
    [InlineData("https://metadata.google.internal", HonuaSafetyViolationCode.SsrfBlocked)]
    [InlineData("https://service.local", HonuaSafetyViolationCode.SsrfBlocked)]
    public void ValidateOrigin_BlocksSsrfAndInsecureTargets(string rawAddress, HonuaSafetyViolationCode expected)
    {
        var policy = new HonuaAgentSafetyPolicy();
        var ex = Assert.Throws<HonuaAgentSafetyViolation>(() => policy.ValidateOrigin(new Uri(rawAddress), "honua_query_features"));
        Assert.Equal(expected, ex.ViolationCode);
    }

    [Fact]
    public void ValidateOrigin_EnforcesOriginAllowlistAndPermitsPublicHttps()
    {
        var policy = new HonuaAgentSafetyPolicy
        {
            AllowedOrigins = new HashSet<string> { "https://gis.example.com:443" },
        };

        Assert.Equal("https://gis.example.com", policy.ValidateOrigin(new Uri("https://gis.example.com/honua")));
        var ex = Assert.Throws<HonuaAgentSafetyViolation>(() => policy.ValidateOrigin(new Uri("https://other.example.com")));
        Assert.Equal(HonuaSafetyViolationCode.OriginNotAllowed, ex.ViolationCode);
    }

    [Fact]
    public void EnforceResponseBudget_AndSanitizeJsonElement_WorkDeterministically()
    {
        using var doc = JsonDocument.Parse("""{"name":"parcel-1","apiKey":"secret","nested":{"bearerToken":"abc","ok":true}}""");
        var sanitized = HonuaAgentSafetyPolicy.SanitizeJsonElement(doc.RootElement);
        Assert.False(sanitized.TryGetProperty("apiKey", out _));
        Assert.False(sanitized.GetProperty("nested").TryGetProperty("bearerToken", out _));
        Assert.True(sanitized.GetProperty("nested").GetProperty("ok").GetBoolean());

        var tinyBudget = new HonuaAgentSafetyPolicy { MaxResponseBytes = 10 };
        var ex = Assert.Throws<HonuaAgentSafetyViolation>(() => tinyBudget.EnforceResponseBudget("honua_query_features", sanitized));
        Assert.Equal(HonuaSafetyViolationCode.ResponseTooLarge, ex.ViolationCode);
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
