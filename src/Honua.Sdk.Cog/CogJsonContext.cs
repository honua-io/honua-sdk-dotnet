// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Text.Json.Serialization;

namespace Honua.Sdk.Cog;

internal sealed class CogPromotionHintPayload
{
    public string? ProcessId { get; init; }

    public string? SubmitUrl { get; init; }

    public string? Guidance { get; init; }
}

internal sealed class CogUnsupportedCapabilityProblemPayload
{
    public string? Type { get; init; }

    public string? Title { get; init; }

    public int? Status { get; init; }

    public string? Detail { get; init; }

    public string? Code { get; init; }

    public string? Disposition { get; init; }

    public CogPromotionHintPayload? Promotion { get; init; }
}

internal sealed class CogBudgetProblemPayload
{
    public string? Type { get; init; }

    public string? Title { get; init; }

    public int? Status { get; init; }

    public string? Detail { get; init; }

    public string? Code { get; init; }

    public string? Surface { get; init; }

    public string? Operation { get; init; }

    public string? Dimension { get; init; }

    public long? Requested { get; init; }

    public long? Limit { get; init; }

    public bool? Retryable { get; init; }

    public int? RetryAfterSeconds { get; init; }

    public CogPromotionHintPayload? Promotion { get; init; }
}

[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    PropertyNameCaseInsensitive = true)]
[JsonSerializable(typeof(CogPromotionHintPayload))]
[JsonSerializable(typeof(CogUnsupportedCapabilityProblemPayload))]
[JsonSerializable(typeof(CogBudgetProblemPayload))]
internal sealed partial class CogJsonContext : JsonSerializerContext;
