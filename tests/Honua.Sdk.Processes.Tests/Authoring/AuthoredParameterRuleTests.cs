// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Text.Json;
using Honua.Sdk.Processes.Authoring;

namespace Honua.Sdk.Processes.Tests.Authoring;

public sealed class AuthoredParameterRuleTests
{
    [Fact]
    public void AllowedValuesAndDefault_ArePublishedInTheParameterType()
    {
        var definition = Define(process => process
            .AddInput("mode", HonuaProcessParameterValueType.Text, input => input.WithAllowedValues("hex", "square").WithDefault("hex"))
            .AddInput("band", HonuaProcessParameterValueType.WholeNumber, input => input.WithAllowedValues("1", "2").WithDefault("2"))
            .AddInput("factor", HonuaProcessParameterValueType.FloatingPoint, input => input.WithDefault("1.5"))
            .AddInput("dissolve", HonuaProcessParameterValueType.Flag, input => input.WithDefault("true")));

        var inputs = definition.ToOgcDescription().Inputs;

        Assert.Equal("""["hex","square"]""", Keyword(inputs["mode"].Schema!.ExtensionData, "enum"));
        Assert.Equal("\"hex\"", Keyword(inputs["mode"].Schema!.ExtensionData, "default"));
        Assert.Equal("[1,2]", Keyword(inputs["band"].Schema!.ExtensionData, "enum"));
        Assert.Equal("2", Keyword(inputs["band"].Schema!.ExtensionData, "default"));
        Assert.Equal("1.5", Keyword(inputs["factor"].Schema!.ExtensionData, "default"));
        Assert.Equal("true", Keyword(inputs["dissolve"].Schema!.ExtensionData, "default"));
    }

    [Theory]
    [InlineData(HonuaProcessParameterValueType.WholeNumber, "two")]
    [InlineData(HonuaProcessParameterValueType.Flag, "yes")]
    [InlineData(HonuaProcessParameterValueType.FloatingPoint, "NaN")]
    public void DefaultOfTheWrongType_IsRefused(HonuaProcessParameterValueType type, string value)
        => Assert.Throws<InvalidOperationException>(() => Define(process => process.AddInput("value", type, input => input.WithDefault(value))));

    [Fact]
    public void DefaultOutsideTheAllowedValues_IsRefused()
        => Assert.Throws<InvalidOperationException>(() => Define(process => process
            .AddInput("mode", HonuaProcessParameterValueType.Text, input => input.WithAllowedValues("hex").WithDefault("square"))));

    [Fact]
    public async Task Harness_AppliesDefaultsAndAllowedValues()
    {
        var definition = Define(process => process
            .AddInput("mode", HonuaProcessParameterValueType.Text, input => input.Required().WithAllowedValues("hex", "square").WithDefault("hex")));
        var harness = new HonuaProcessTestHarness(new EchoModeExecutor(), definition);

        var defaulted = await harness.RunAsync(new Dictionary<string, string>());
        var refused = await Assert.ThrowsAsync<InvalidOperationException>(
            () => harness.RunAsync(new Dictionary<string, string> { ["mode"] = "circle" }));

        Assert.Equal("hex", defaulted.Result.Outputs["mode"]);
        Assert.Contains("circle", refused.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void CircularPlan_IsRefused()
    {
        var plan = HonuaProcessAuthoring.DefinePlan("plan")
            .AddStep("first", "queryFeatures")
            .AddStep("a", "aggregate", step => step.DependsOn("first", "c"))
            .AddStep("b", "aggregate", step => step.DependsOn("a"))
            .AddStep("c", "aggregate", step => step.DependsOn("b"));

        var error = Assert.Throws<InvalidOperationException>(() => plan.Build());

        Assert.Contains("a, b, c", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void StepsDeclaredBeforeTheirDependencies_AreAccepted()
        => Assert.Equal(2, HonuaProcessAuthoring.DefinePlan("plan")
            .AddStep("last", "export", step => step.DependsOn("first"))
            .AddStep("first", "queryFeatures")
            .Build().Steps.Count);

    private static string? Keyword(Dictionary<string, JsonElement> schema, string name) =>
        schema.TryGetValue(name, out var value) ? value.GetRawText() : null;

    private static HonuaProcessDefinition Define(Func<HonuaProcessBuilder, HonuaProcessBuilder> configure) =>
        configure(HonuaProcessAuthoring.DefineProcess("sample.echo").WithTitle("Echo"))
            .AddOutput("mode", HonuaProcessArtifactKind.Scalar)
            .Build();

    private sealed class EchoModeExecutor : IHonuaProcessExecutor
    {
        public string ProcessId => "sample.echo";

        public Task<HonuaProcessJobResult> ExecuteAsync(
            HonuaProcessJobInput job, IHonuaProcessExecutionContext context, CancellationToken cancellationToken)
            => Task.FromResult(HonuaProcessJobResult.Success(new Dictionary<string, string> { ["mode"] = job.GetRequired("mode") }));
    }
}
