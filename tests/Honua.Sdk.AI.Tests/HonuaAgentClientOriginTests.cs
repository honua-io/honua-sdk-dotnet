// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Net;
using System.Text;
using System.Text.Json;
using Honua.Sdk.Abstractions.Features;
using Honua.Sdk.Admin.Extensions;
using Honua.Sdk.AI.Extensions;
using Honua.Sdk.AI.Models;
using Honua.Sdk.AI.Safety;
using Honua.Sdk.GeoServices.Extensions;
using Honua.Sdk.Processes.Extensions;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using Xunit;

namespace Honua.Sdk.AI.Tests;

public sealed class HonuaAgentClientOriginTests
{
    private const string PermittedOrigin = "https://permitted.example.com";
    private const string LayerArguments = """{"service_id":"parcels","layer_id":0}""";

    private static readonly Uri RefusedAddress = new("https://10.0.0.5");

    [Theory]
    [InlineData("honua_query_features", LayerArguments)]
    [InlineData("honua_describe_layer", LayerArguments)]
    [InlineData("honua_portal_search", """{"query":"parcels"}""")]
    [InlineData("honua_gp_list_processes", "{}")]
    [InlineData("honua_admin_diagnostics", "{}")]
    public async Task ClientOnARefusedOriginSendsNoRequestWhateverTargetOriginSays(string toolName, string arguments)
    {
        using var server = new RecordingHandler();
        var services = RegisterClients(server, RefusedAddress);
        services.AddHonuaAI(o => o.TargetOrigin = new Uri(PermittedOrigin));
        await using var provider = services.BuildServiceProvider();

        var result = await InvokeAsync(provider, toolName, arguments);

        Assert.Empty(server.RequestedOrigins);
        Assert.Equal("agent.safety.ssrf_blocked", result.Error?.Code);
    }

    [Fact]
    public async Task CatalogSearchValidatesTheCatalogClientOrigin()
    {
        using var server = new RecordingHandler();
        var services = new ServiceCollection();
        services.AddHonuaCatalog(o =>
        {
            o.BaseAddress = RefusedAddress;
            o.PrimaryHttpMessageHandlerFactory = () => server;
        });
        services.AddHonuaAI(o => o.TargetOrigin = new Uri(PermittedOrigin));
        await using var provider = services.BuildServiceProvider();

        var result = await InvokeAsync(provider, "honua_portal_search", """{"query":"parcels"}""");

        Assert.Empty(server.RequestedOrigins);
        Assert.Equal("agent.safety.ssrf_blocked", result.Error?.Code);
    }

    [Fact]
    public async Task EachToolIsCheckedAgainstTheOriginOfItsOwnClient()
    {
        using var server = new RecordingHandler();
        var services = new ServiceCollection();
        services.AddHonuaFeatureServer(o =>
        {
            o.BaseAddress = new Uri("https://93.184.216.34/honua");
            o.PrimaryHttpMessageHandlerFactory = () => server;
        });
        services.AddHonuaProcesses(o =>
        {
            o.BaseAddress = new Uri("https://93.184.216.35");
            o.PrimaryHttpMessageHandlerFactory = () => server;
        });
        services.AddHonuaAI(o => o.Policy = new HonuaAgentSafetyPolicy
        {
            AllowedOrigins = new HashSet<string> { "https://93.184.216.34" },
        });
        await using var provider = services.BuildServiceProvider();

        var features = await InvokeAsync(provider, "honua_query_features", LayerArguments);
        var processes = await InvokeAsync(provider, "honua_gp_list_processes", "{}");

        Assert.True(features.Ok, features.Error?.Message);
        Assert.Equal("agent.safety.origin_not_allowed", processes.Error?.Code);
        Assert.Equal(["https://93.184.216.34"], server.RequestedOrigins.Distinct());
    }

    [Fact]
    public async Task ClientWithNoKnownOriginDoesNotBorrowTheOriginOfAnother()
    {
        var customClient = new Mock<IHonuaFeatureQueryClient>(MockBehavior.Strict);
        customClient.SetupGet(client => client.ProviderName).Returns("custom");
        var services = new ServiceCollection();
        services.AddHonuaFeatureServer(o => o.BaseAddress = new Uri(PermittedOrigin));
        services.AddSingleton(customClient.Object);
        services.AddHonuaAI();
        await using var provider = services.BuildServiceProvider();

        var result = await InvokeAsync(provider, "honua_query_features", LayerArguments);

        Assert.Equal("agent.safety.origin_not_allowed", result.Error?.Code);
    }

    private static ServiceCollection RegisterClients(RecordingHandler server, Uri baseAddress)
    {
        var services = new ServiceCollection();
        services.AddHonuaFeatureServer(o =>
        {
            o.BaseAddress = baseAddress;
            o.PrimaryHttpMessageHandlerFactory = () => server;
        });
        services.AddHonuaPortal(o =>
        {
            o.BaseAddress = baseAddress;
            o.PrimaryHttpMessageHandlerFactory = () => server;
        });
        services.AddHonuaProcesses(o =>
        {
            o.BaseAddress = baseAddress;
            o.PrimaryHttpMessageHandlerFactory = () => server;
        });
        services.AddHonuaAdmin(o =>
        {
            o.BaseAddress = baseAddress;
            o.PrimaryHttpMessageHandlerFactory = () => server;
        });
        return services;
    }

    private static Task<HonuaToolResult> InvokeAsync(ServiceProvider provider, string toolName, string arguments)
        => provider.GetRequiredService<HonuaAgentToolkit>()
            .InvokeAsync(toolName, JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(arguments));

    private sealed class RecordingHandler : HttpMessageHandler
    {
        public List<string> RequestedOrigins { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            RequestedOrigins.Add(request.RequestUri!.GetLeftPart(UriPartial.Authority));
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                RequestMessage = request,
                Content = new StringContent("""{"objectIdFieldName":"OBJECTID","features":[]}""", Encoding.UTF8, "application/json"),
            });
        }
    }
}
