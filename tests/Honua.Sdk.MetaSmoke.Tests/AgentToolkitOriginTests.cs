// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using Honua.Sdk.AI;
using Honua.Sdk.AI.Extensions;
using Honua.Sdk.AI.Safety;
using Honua.Sdk.Grpc.Extensions;
using Honua.Sdk.OgcFeatures.Extensions;
using Honua.Sdk.OgcFeatures.Wfs.Extensions;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Honua.Sdk.MetaSmoke.Tests;

public sealed class AgentToolkitOriginTests
{
    [Fact]
    public async Task TwoPortLocalSetupRunsAQueryWithoutOriginSettings()
    {
        using var server = new EmptyGrpcResponseHandler();
        await using var provider = BuildLocalSetup(server, new HonuaAgentSafetyPolicy { AllowPrivateNetworks = true });

        var result = await QueryAsync(provider);

        Assert.True(result.Ok, result.Error?.Message);
        Assert.Equal(["http://localhost:18081"], server.RequestedOrigins);
    }

    [Fact]
    public async Task TwoPortLocalSetupValidatesThePortTheQueryUses()
    {
        using var server = new EmptyGrpcResponseHandler();
        await using var provider = BuildLocalSetup(server, new HonuaAgentSafetyPolicy
        {
            AllowPrivateNetworks = true,
            AllowedOrigins = new HashSet<string> { "http://localhost:18080" },
        });

        var result = await QueryAsync(provider);

        Assert.Equal("agent.safety.origin_not_allowed", result.Error?.Code);
        Assert.Empty(server.RequestedOrigins);
    }

    [Fact]
    public async Task GrpcQueryClientIsCheckedAgainstItsRegisteredOrigin()
    {
        var services = new ServiceCollection();
        services.AddHonuaGrpc(o => o.BaseAddress = new Uri("https://10.0.0.5"));
        services.AddHonuaAI(o => o.TargetOrigin = new Uri("https://permitted.example.com"));
        await using var provider = services.BuildServiceProvider();

        var result = await QueryAsync(provider);

        Assert.Equal("agent.safety.ssrf_blocked", result.Error?.Code);
    }

    [Theory]
    [InlineData("ogc-features")]
    [InlineData("wfs")]
    public async Task QueryClientThatCannotAddressALayerGivesNoLayerTool(string protocol)
    {
        var origin = new Uri("https://gis.example.com");
        var services = new ServiceCollection();
        _ = protocol == "wfs"
            ? services.AddHonuaWfs(o => o.BaseAddress = origin)
            : services.AddHonuaOgcFeatures(o => o.BaseAddress = origin);
        services.AddHonuaAI();
        await using var provider = services.BuildServiceProvider();

        Assert.Empty(provider.GetRequiredService<HonuaAgentToolkit>().ListTools());
        Assert.Equal("capability_not_configured", (await QueryAsync(provider)).Error?.Code);
    }

    [Fact]
    public async Task DefaultSetupListsTheToolsOfItsClients()
    {
        var services = new ServiceCollection();
        services.AddHonua(o => o.BaseAddress = new Uri("https://gis.example.com"));
        services.AddHonuaAI();
        await using var provider = services.BuildServiceProvider();

        Assert.Equal(
            [
                "honua_query_features",
                "honua_describe_layer",
                "honua_list_services",
                "honua_portal_search",
                "honua_gp_list_processes",
                "honua_gp_get_job",
                "honua_admin_diagnostics",
            ],
            provider.GetRequiredService<HonuaAgentToolkit>().ListTools().Select(tool => tool.Name));
    }

    [Fact]
    public async Task SetupWithoutALayerModuleListsNoLayerTool()
    {
        var services = new ServiceCollection();
        services.AddHonua(o =>
        {
            o.BaseAddress = new Uri("https://gis.example.com");
            o.UseGrpc = false;
            o.UseAdmin = false;
        });
        services.AddHonuaAI();
        await using var provider = services.BuildServiceProvider();

        Assert.Equal(
            ["honua_gp_list_processes", "honua_gp_get_job"],
            provider.GetRequiredService<HonuaAgentToolkit>().ListTools().Select(tool => tool.Name));
    }

    private static ServiceProvider BuildLocalSetup(EmptyGrpcResponseHandler server, HonuaAgentSafetyPolicy policy)
    {
        var services = new ServiceCollection();
        services.AddHonua(o =>
        {
            o.BaseAddress = new Uri("http://localhost:18080");
            o.GrpcBaseAddress = new Uri("http://localhost:18081");
            o.EnableRetry = false;
            o.PrimaryHttpMessageHandlerFactory = () => server;
        });
        services.AddHonuaAI(o => o.Policy = policy);
        return services.BuildServiceProvider();
    }

    private static Task<AI.Models.HonuaToolResult> QueryAsync(ServiceProvider provider)
        => provider.GetRequiredService<HonuaAgentToolkit>().InvokeAsync(
            "honua_query_features",
            JsonSerializer.Deserialize<Dictionary<string, JsonElement>>("""{"service_id":"parcels","layer_id":0}"""));

    private sealed class EmptyGrpcResponseHandler : HttpMessageHandler
    {
        private static readonly byte[] EmptyMessageFrame = new byte[5];

        public List<string> RequestedOrigins { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            RequestedOrigins.Add(request.RequestUri!.GetLeftPart(UriPartial.Authority));
            var content = new ByteArrayContent(EmptyMessageFrame);
            content.Headers.ContentType = new MediaTypeHeaderValue("application/grpc");
            var response = new HttpResponseMessage(HttpStatusCode.OK)
            {
                Version = HttpVersion.Version20,
                RequestMessage = request,
                Content = content,
            };
            response.TrailingHeaders.Add("grpc-status", "0");
            return Task.FromResult(response);
        }
    }
}
