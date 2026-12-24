// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Globalization;
using System.Numerics;

namespace Honua.Sdk.Geometry.Vector.Internal;

internal readonly record struct ParquetDecimalType(int Precision, int Scale);

// A Parquet decimal is a whole number and the count of its digits after the point. It can hold more digits than System.Decimal.
internal readonly record struct ParquetDecimal(BigInteger Unscaled, int Scale)
{
    public static ParquetDecimal FromBigEndian(ReadOnlySpan<byte> unscaled, int scale)
        => new(new BigInteger(unscaled, isUnsigned: false, isBigEndian: true), scale);

    public override string ToString()
    {
        var digits = BigInteger.Abs(Unscaled).ToString(CultureInfo.InvariantCulture).PadLeft(Scale + 1, '0');
        var sign = Unscaled.Sign < 0 ? "-" : string.Empty;
        return Scale == 0 ? sign + digits : $"{sign}{digits[..^Scale]}.{digits[^Scale..]}";
    }
}
