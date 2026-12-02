// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

namespace Honua.Sdk.Field.Measurement;

/// <summary>A point in image pixel space.</summary>
public readonly record struct PixelPoint(double X, double Y);

/// <summary>Converts image pixel measurements into real-world lengths and areas using a known reference feature.</summary>
public sealed class ReferenceScale
{
    private ReferenceScale(double metersPerPixel) => MetersPerPixel = metersPerPixel;

    /// <summary>Real-world metres represented by one pixel.</summary>
    public double MetersPerPixel { get; }

    /// <summary>Builds a scale from a reference feature's real-world length in metres and measured pixel length.</summary>
    public static ReferenceScale FromReference(double referenceRealMeters, double referencePixelLength)
    {
        Require(referenceRealMeters, nameof(referenceRealMeters));
        Require(referencePixelLength, nameof(referencePixelLength));
        return new ReferenceScale(referenceRealMeters / referencePixelLength);
    }

    /// <summary>Converts a pixel length to real-world metres.</summary>
    public double LengthMeters(double pixelLength)
    {
        if (pixelLength < 0 || double.IsNaN(pixelLength))
        {
            throw new ArgumentOutOfRangeException(nameof(pixelLength), pixelLength, "Pixel length must be non-negative.");
        }

        return pixelLength * MetersPerPixel;
    }

    /// <summary>Converts a pixel area to real-world square metres.</summary>
    public double AreaSquareMeters(double pixelArea)
    {
        if (pixelArea < 0 || double.IsNaN(pixelArea))
        {
            throw new ArgumentOutOfRangeException(nameof(pixelArea), pixelArea, "Pixel area must be non-negative.");
        }

        return pixelArea * MetersPerPixel * MetersPerPixel;
    }

    /// <summary>Computes the real-world distance in metres between two image points.</summary>
    public double DistanceMeters(PixelPoint first, PixelPoint second)
    {
        var dx = first.X - second.X;
        var dy = first.Y - second.Y;
        return LengthMeters(Math.Sqrt((dx * dx) + (dy * dy)));
    }

    private static void Require(double value, string name)
    {
        if (value <= 0 || double.IsNaN(value) || double.IsInfinity(value))
        {
            throw new ArgumentOutOfRangeException(name, value, "Reference measurements must be positive and finite.");
        }
    }
}
