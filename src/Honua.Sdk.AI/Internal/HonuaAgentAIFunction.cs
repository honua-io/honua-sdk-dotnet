// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Text.Json;
using Honua.Sdk.AI.Models;
using Microsoft.Extensions.AI;

namespace Honua.Sdk.AI.Internal;

internal sealed class HonuaAgentAIFunction : AIFunction
{
    private readonly HonuaAgentToolkit _toolkit;
    private readonly HonuaToolSpec _spec;
    private readonly IReadOnlyDictionary<string, object?> _additionalProperties;

    internal HonuaAgentAIFunction(HonuaAgentToolkit toolkit, HonuaToolSpec spec)
    {
        _toolkit = toolkit;
        _spec = spec;
        _additionalProperties = HonuaToolHints.FromSpec(spec).ToAdditionalProperties();
    }

    public override string Name => _spec.Name;

    public override string Description => _spec.Description;

    public override JsonElement JsonSchema => _spec.InputSchema;

    public override IReadOnlyDictionary<string, object?> AdditionalProperties => _additionalProperties;

    protected override async ValueTask<object?> InvokeCoreAsync(
        AIFunctionArguments arguments,
        CancellationToken cancellationToken)
    {
        var converted = HonuaAIFunctionArgumentWriter.ToJsonElements(arguments);
        var result = await _toolkit.InvokeAsync(_spec.Name, converted, cancellationToken).ConfigureAwait(false);
        return result.ToJsonElement();
    }
}
