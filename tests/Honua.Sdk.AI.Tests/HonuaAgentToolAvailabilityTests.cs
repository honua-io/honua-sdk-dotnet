// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Abstractions.Features;
using Honua.Sdk.Abstractions.Scenes;
using Honua.Sdk.Admin;
using Honua.Sdk.Admin.Catalog;
using Honua.Sdk.AI.Extensions;
using Honua.Sdk.AI.Mcp;
using Honua.Sdk.AI.Safety;
using Honua.Sdk.GeoServices.Extensions;
using Honua.Sdk.GeoServices.FeatureServer;
using Honua.Sdk.GeoServices.Portal;
using Honua.Sdk.Processes;
using Honua.Sdk.Processes.Extensions;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using Xunit;

namespace Honua.Sdk.AI.Tests;

public sealed class HonuaAgentToolAvailabilityTests
{
    private static readonly Uri Origin = new("https://gis.example.com");

    private static readonly Dictionary<string, HonuaAgentClients> ClientsByName = new()
    {
        ["SourceFactory"] = new() { SourceFactory = Mock.Of<IHonuaSourceFactory>() },
        ["FeatureQueryClient"] = new() { FeatureQueryClient = Mock.Of<IHonuaFeatureQueryClient>() },
        ["FeatureDescriptorClient"] = new() { FeatureDescriptorClient = Mock.Of<IHonuaFeatureDescriptorClient>() },
        ["FeatureServerClient"] = new() { FeatureServerClient = Mock.Of<IHonuaFeatureServerClient>() },
        ["SceneClient"] = new() { SceneClient = Mock.Of<IHonuaSceneClient>() },
        ["PortalClient"] = new() { PortalClient = Mock.Of<IHonuaPortalClient>() },
        ["CatalogClient"] = new() { CatalogClient = Mock.Of<IHonuaCatalogClient>() },
        ["ProcessesClient"] = new() { ProcessesClient = Mock.Of<IHonuaProcessesClient>() },
        ["AdminOpsClient"] = new() { AdminOpsClient = Mock.Of<IHonuaAdminOpsClient>() },
        ["AdminObservabilityClient"] = new() { AdminObservabilityClient = Mock.Of<IHonuaAdminObservabilityClient>() },
    };

    [Theory]
    [InlineData("SourceFactory", "honua_query_features", "honua_describe_layer")]
    [InlineData("FeatureQueryClient", "honua_query_features")]
    [InlineData("FeatureDescriptorClient", "honua_describe_layer")]
    [InlineData("FeatureServerClient", "honua_query_features", "honua_describe_layer", "honua_list_services", "honua_list_layers", "honua_layer_count", "honua_layer_statistics")]
    [InlineData("SceneClient", "honua_list_scenes", "honua_resolve_scene")]
    [InlineData("PortalClient", "honua_portal_search")]
    [InlineData("CatalogClient", "honua_list_services", "honua_portal_search")]
    [InlineData("ProcessesClient", "honua_gp_list_processes", "honua_gp_execute", "honua_gp_get_job")]
    [InlineData("AdminOpsClient", "honua_admin_diagnostics")]
    [InlineData("AdminObservabilityClient", "honua_admin_diagnostics")]
    public void EachClient_BringsTheToolsItCanServe(string clientName, params string[] expected)
    {
        var toolkit = Toolkit(ClientsByName[clientName]);

        Assert.Equal(expected, toolkit.ListTools().Select(tool => tool.Name));
        Assert.Equal(expected, toolkit.GetAIFunctions().Select(function => function.Name));
        Assert.Equal(expected, toolkit.ToMcpTools().Select(tool => tool.GetProperty("name").GetString()!));
        Assert.Equal(expected, toolkit.ToAnthropicTools().Select(tool => tool.GetProperty("name").GetString()!));
        Assert.Equal(expected, toolkit.ToOpenAiTools().Select(tool => tool.GetProperty("function").GetProperty("name").GetString()!));
    }

    [Theory]
    [InlineData(FeatureProtocolIds.OgcFeatures)]
    [InlineData(FeatureProtocolIds.Wfs)]
    public void ClientThatCannotAddressALayer_BringsNoLayerTool(string protocol)
    {
        var query = new Mock<IHonuaFeatureQueryClient>();
        query.SetupGet(client => client.ProviderName).Returns(protocol);
        var descriptor = new Mock<IHonuaFeatureDescriptorClient>();
        descriptor.SetupGet(client => client.ProviderName).Returns(protocol);

        Assert.Empty(Toolkit(new() { FeatureQueryClient = query.Object, FeatureDescriptorClient = descriptor.Object }).ListTools());
    }

    [Fact]
    public void ToolOnAnOriginThePolicyRefuses_IsNotListed()
    {
        var unknownOrigin = new HonuaAgentToolkit(ClientsByName["SceneClient"]);
        var refusedOrigin = new HonuaAgentToolkit(
            ClientsByName["SceneClient"] with { TargetOrigin = Origin },
            new HonuaAgentToolkitOptions
            {
                Policy = new HonuaAgentSafetyPolicy { AllowedOrigins = new HashSet<string> { "https://other.example.com" } },
            });

        Assert.Empty(unknownOrigin.ListTools());
        Assert.Empty(refusedOrigin.ListTools());
    }

    [Fact]
    public void RegisteredClients_DecideWhichToolsAreListed()
    {
        var services = new ServiceCollection();
        services.AddHonuaFeatureServer(o => o.BaseAddress = Origin);
        services.AddHonuaProcesses(o => o.BaseAddress = Origin);
        services.AddHonuaAI();
        using var provider = services.BuildServiceProvider();

        Assert.Equal(
            ["honua_query_features", "honua_describe_layer", "honua_list_services", "honua_list_layers", "honua_layer_count", "honua_layer_statistics", "honua_gp_list_processes", "honua_gp_get_job"],
            provider.GetRequiredService<HonuaAgentToolkit>().ListTools().Select(tool => tool.Name));
    }

    [Fact]
    public void EachSpec_NamesTheClientsThatCanServeIt()
    {
        foreach (var spec in Tools.HonuaAgentToolRegistry.CreateDefault().ListTools())
        {
            Assert.NotEmpty(spec.RequiredClients);
            Assert.All(spec.RequiredClients, name => Assert.Contains(spec.Name, Toolkit(ClientsByName[name]).ListTools().Select(tool => tool.Name)));
        }
    }

    [Fact]
    public async Task WithoutAClient_TheListIsEmptyAndSaysWhy()
    {
        var services = new ServiceCollection();
        services.AddHonuaAI();
        await using var provider = services.BuildServiceProvider();
        var toolkit = provider.GetRequiredService<HonuaAgentToolkit>();

        var tools = toolkit.ListTools();

        Assert.Empty(tools);
        Assert.Contains("No Honua client is configured", tools.EmptyReason, StringComparison.Ordinal);
        Assert.Equal(13, tools.Omitted.Count);
        Assert.Equal("capability_not_configured", (await toolkit.InvokeAsync("honua_list_scenes")).Error!.Code);
    }

    [Fact]
    public async Task SourceFactoryThatRefusesAnUnknownService_StillServesTheLayerTools()
    {
        var factory = new Mock<IHonuaSourceFactory>();
        factory.Setup(f => f.Layer(It.IsAny<string>(), It.IsAny<int>())).Throws(new KeyNotFoundException());
        var services = new ServiceCollection();
        services.AddSingleton(factory.Object);
        services.AddHonuaAI(options => options.TargetOrigin = Origin);
        await using var provider = services.BuildServiceProvider();

        Assert.Equal(
            ["honua_query_features", "honua_describe_layer"],
            provider.GetRequiredService<HonuaAgentToolkit>().ListTools().Select(tool => tool.Name));
    }

    [Fact]
    public void OmittedTool_NamesWhatIsMissing()
    {
        var tools = Toolkit(ClientsByName["SceneClient"]).ListTools();

        Assert.Null(tools.EmptyReason);
        var query = Assert.Single(tools.Omitted, tool => tool.Name == "honua_query_features");
        Assert.Contains("SourceFactory or FeatureQueryClient or FeatureServerClient", query.Reason, StringComparison.Ordinal);
    }

    [Fact]
    public void ToolWithoutAnImplementation_IsNotListed()
    {
        var registry = Tools.HonuaAgentToolRegistry.CreateDefault();
        registry.Register(registry.Get("honua_list_scenes") with { Name = "my_tool" });
        var toolkit = new HonuaAgentToolkit(
            ClientsByName["SceneClient"] with { TargetOrigin = Origin },
            new HonuaAgentToolkitOptions { Registry = registry });

        Assert.Equal(["honua_list_scenes", "honua_resolve_scene"], toolkit.ListTools().Select(tool => tool.Name));
    }

    [Fact]
    public void LocalAndBridgedTools_GiveOneFunctionPerName()
    {
        var mcp = Mock.Of<IHonuaMcpClient>();
        AIFunction[] bridged = new[] { "honua_list_scenes", "server_tool", "server_tool" }
            .Select(name => mcp.ToAIFunction(new McpToolDefinition { Name = name, Description = "bridged" }))
            .ToArray();

        var functions = Toolkit(ClientsByName["SceneClient"]).GetAIFunctions(bridged);

        Assert.Equal(["honua_list_scenes", "honua_resolve_scene", "server_tool"], functions.Select(function => function.Name));
        Assert.NotEqual("bridged", functions[0].Description);
        Assert.Same(bridged[1], functions[2]);
    }

    private static HonuaAgentToolkit Toolkit(HonuaAgentClients clients) => new(
        clients with { TargetOrigin = Origin },
        new HonuaAgentToolkitOptions { Policy = new HonuaAgentSafetyPolicy { AllowMutations = true } });
}
