// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.AI;
using Honua.Sdk.AI.Extensions;

namespace Microsoft.Extensions.DependencyInjection;

/// <summary>Root-namespace dependency injection helpers for <see cref="HonuaAgentToolkit"/>.</summary>
public static class HonuaAIServiceCollectionExtensions
{
    /// <summary>Registers <see cref="HonuaAgentToolkit"/> pinned to <paramref name="targetOrigin"/> with optional configuration overrides.</summary>
    public static IServiceCollection AddHonuaAI(
        this IServiceCollection services,
        Uri targetOrigin,
        Action<HonuaAgentToolkitOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(targetOrigin);
        return services.AddHonuaAI(options =>
        {
            options.TargetOrigin = targetOrigin;
            configure?.Invoke(options);
        });
    }
}
