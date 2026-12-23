// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Text.RegularExpressions;
using Honua.Sdk.AI.Extensions;
using Honua.Sdk.AI.Safety;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Honua.Sdk.AI.Tests;

internal static partial class CheckedOrigin
{
    public static async Task<string> OfToolAsync(IServiceCollection registeredClients, string toolName)
    {
        var services = new ServiceCollection();
        foreach (var registration in registeredClients)
        {
            services.Add(registration);
        }

        services.AddHonuaAI(o => o.Policy = new HonuaAgentSafetyPolicy { AllowedOrigins = new HashSet<string>() });
        await using var provider = services.BuildServiceProvider();
        var result = await provider.GetRequiredService<HonuaAgentToolkit>().InvokeAsync(toolName);
        return RefusedOrigin().Match(result.Error!.Message).Groups[1].Value;
    }

    [GeneratedRegex("^Origin '(.+)' is not in HonuaAgentSafetyPolicy.AllowedOrigins")]
    private static partial Regex RefusedOrigin();
}
