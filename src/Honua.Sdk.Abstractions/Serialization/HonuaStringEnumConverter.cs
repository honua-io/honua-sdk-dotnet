// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Text.Json;
using System.Text.Json.Serialization;

namespace Honua.Sdk.Abstractions.Serialization;

/// <summary>Reads and writes an enum by name, and reads a value this SDK version does not know as the enum's <c>Unknown</c> member.</summary>
public sealed class HonuaStringEnumConverter<TEnum> : JsonConverter<TEnum>
    where TEnum : struct, Enum
{
    private static readonly TEnum Unknown = Enum.Parse<TEnum>(nameof(Unknown));

    private readonly JsonConverter<TEnum> _names =
        (JsonConverter<TEnum>)new JsonStringEnumConverter<TEnum>().CreateConverter(typeof(TEnum), new JsonSerializerOptions());

    /// <summary>Reads a name or a number.</summary>
    public override TEnum Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType is not (JsonTokenType.String or JsonTokenType.Number))
        {
            throw new JsonException($"Expected the name of a {typeof(TEnum).Name} value.");
        }

        try
        {
            var value = _names.Read(ref reader, typeToConvert, options);
            return Enum.IsDefined(value) ? value : Unknown;
        }
        catch (JsonException)
        {
            return Unknown;
        }
    }

    /// <summary>Writes the name.</summary>
    public override void Write(Utf8JsonWriter writer, TEnum value, JsonSerializerOptions options) =>
        _names.Write(writer, value, options);
}
