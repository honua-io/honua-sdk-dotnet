// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Text.Json;
using Honua.Sdk.AI.Internal;
using Honua.Sdk.AI.Models;
using Microsoft.Extensions.AI;

namespace Honua.Sdk.AI.Safety;

/// <summary>Applies <see cref="HonuaAgentSafetyPolicy"/> to any <see cref="AIFunction"/>.</summary>
public static class HonuaSafetyPolicyAIFunctionExtensions
{
    /// <summary>Wraps a function so every call is authorized by the policy, which is read-only by default; a function without a read-only hint counts as a write.</summary>
    public static AIFunction WithSafetyPolicy(this AIFunction function, HonuaAgentSafetyPolicy? policy = null)
    {
        ArgumentNullException.ThrowIfNull(function);
        return new PolicyEnforcedAIFunction(function, policy ?? new HonuaAgentSafetyPolicy());
    }

    private sealed class PolicyEnforcedAIFunction : DelegatingAIFunction
    {
        private readonly HonuaAgentSafetyPolicy _policy;
        private readonly HonuaToolSpec _spec;

        internal PolicyEnforcedAIFunction(AIFunction function, HonuaAgentSafetyPolicy policy)
            : base(function)
        {
            _policy = policy;
            var hints = HonuaToolHints.FromDeclaredHints(function.AdditionalProperties, function.Name);
            _spec = new HonuaToolSpec
            {
                Name = function.Name,
                Title = hints.Title,
                Description = function.Description,
                InputSchema = function.JsonSchema,
                Effect = hints.Effect,
                IsMutating = hints.IsDestructive,
            };
        }

        protected override async ValueTask<object?> InvokeCoreAsync(
            AIFunctionArguments arguments,
            CancellationToken cancellationToken)
        {
            var requested = HonuaAIFunctionArgumentWriter.ToJsonElements(arguments);
            var authorized = await _policy
                .AuthorizeAsync(_spec, requested, cancellationToken)
                .ConfigureAwait(false);
            var forwarded = new AIFunctionArguments { Services = arguments.Services, Context = arguments.Context };
            foreach (var (name, value) in authorized)
            {
                var changedByPolicy = !JsonElement.DeepEquals(value, requested[name]);
                forwarded[name] = changedByPolicy ? value : arguments[name];
            }

            var result = await base.InvokeCoreAsync(forwarded, cancellationToken).ConfigureAwait(false);
            if (result is null)
            {
                return null;
            }

            var returned = ToJson(result);
            var sanitized = HonuaAgentSafetyPolicy.SanitizeJsonElement(returned);
            _policy.EnforceResponseBudget(_spec.Name, sanitized);
            return JsonElement.DeepEquals(returned, sanitized) ? result : sanitized;
        }

        private JsonElement ToJson(object result)
            => result is JsonElement json
                ? json
                : JsonSerializer.SerializeToElement(result, JsonSerializerOptions.GetTypeInfo(result.GetType()));
    }
}
