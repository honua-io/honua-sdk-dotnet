// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

namespace Honua.Sdk.Grpc;

internal static partial class CoordinateSequenceCodec
{
    private readonly record struct CoordinateLayout
    {
        public int Stride { get; init; }
        public bool HasZ { get; init; }
        public bool HasM { get; init; }
    }

    internal readonly record struct OrdinatePresence
    {
        public bool HasZ { get; init; }
        public bool HasM { get; init; }
    }

    internal readonly record struct OrdinateValues
    {
        public double X { get; init; }
        public double Y { get; init; }
        public double Z { get; init; }
        public double M { get; init; }
    }

    private sealed class TransformAxes
    {
        public double ScaleX { get; init; }
        public double ScaleY { get; init; }
        public double ScaleZ { get; init; }
        public double ScaleM { get; init; }
        public double TranslateX { get; init; }
        public double TranslateY { get; init; }
        public double TranslateZ { get; init; }
        public double TranslateM { get; init; }
    }

    private struct QuantizedAccumulator
    {
        public long X;
        public long Y;
        public long Z;
        public long M;
    }
}
