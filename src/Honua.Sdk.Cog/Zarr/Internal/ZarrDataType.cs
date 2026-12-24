// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Globalization;

namespace Honua.Sdk.Cog.Zarr.Internal;

internal static class ZarrDataType
{
    private const int BitsPerByte = 8;
    private const int BytesPerUnicodeCharacter = 4;

    // Null when the elements have no fixed width that the type name tells.
    public static int? ElementSize(ZarrArrayMetadata metadata) => metadata switch
    {
        { DataType: null } => null,
        { Format: ZarrFormatVersion.V2, DataType: var type } => NumPyElementSize(type),
        { DataType: "bool" } => 1,
        { DataType: var type } => TrailingNumber(type) is { } bits && bits % BitsPerByte == 0 ? bits / BitsPerByte : null,
    };

    // A NumPy type is a byte order, a kind and a size, and a time type adds its unit, as in "<M8[ns]".
    private static int? NumPyElementSize(string type)
    {
        const int kindPosition = 1;
        var size = TrailingNumber(type.Split('[')[0]);
        return type.Length > kindPosition && type[kindPosition] == 'U' ? size * BytesPerUnicodeCharacter : size;
    }

    private static int? TrailingNumber(string type)
        => int.TryParse(type[type.TrimEnd("0123456789".ToCharArray()).Length..], NumberStyles.None, CultureInfo.InvariantCulture, out var number) && number > 0
            ? number
            : null;
}
