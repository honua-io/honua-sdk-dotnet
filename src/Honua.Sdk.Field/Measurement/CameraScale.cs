// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

namespace Honua.Sdk.Field.Measurement;

/// <summary>Physical lens and image-sensor parameters used to derive pixel focal length.</summary>
public readonly record struct CameraSensorGeometry(
    double FocalLengthMillimeters,
    double SensorWidthMillimeters,
    double ImageWidthPixels);

/// <summary>Converts image pixel measurements into real-world metres from camera intrinsics and subject distance.</summary>
public sealed class CameraScale
{
    private CameraScale(double focalLengthPixels, double distanceMeters)
    {
        FocalLengthPixels = focalLengthPixels;
        DistanceMeters = distanceMeters;
    }

    /// <summary>Focal length expressed in pixels of the captured image.</summary>
    public double FocalLengthPixels { get; }

    /// <summary>Distance from the camera to the subject plane in metres.</summary>
    public double DistanceMeters { get; }

    /// <summary>Real-world metres represented by one pixel at the subject distance.</summary>
    public double MetersPerPixel => DistanceMeters / FocalLengthPixels;

    /// <summary>Builds a scale directly from a focal length in pixels and a subject distance in metres.</summary>
    public static CameraScale FromFocalLengthPixels(double focalLengthPixels, double distanceMeters)
    {
        Require(focalLengthPixels, nameof(focalLengthPixels));
        Require(distanceMeters, nameof(distanceMeters));
        return new CameraScale(focalLengthPixels, distanceMeters);
    }

    /// <summary>Builds a scale from physical camera sensor geometry and a subject distance in metres.</summary>
    public static CameraScale FromSensor(CameraSensorGeometry sensor, double distanceMeters)
    {
        Require(sensor.FocalLengthMillimeters, nameof(sensor));
        Require(sensor.SensorWidthMillimeters, nameof(sensor));
        Require(sensor.ImageWidthPixels, nameof(sensor));
        var focalLengthPixels = sensor.FocalLengthMillimeters * sensor.ImageWidthPixels / sensor.SensorWidthMillimeters;
        return FromFocalLengthPixels(focalLengthPixels, distanceMeters);
    }

    /// <summary>Converts a pixel length to real-world metres at the subject distance.</summary>
    public double LengthMeters(double pixelLength)
    {
        if (pixelLength < 0 || double.IsNaN(pixelLength))
        {
            throw new ArgumentOutOfRangeException(nameof(pixelLength), pixelLength, "Pixel length must be non-negative.");
        }

        return pixelLength * MetersPerPixel;
    }

    /// <summary>Computes the real-world distance in metres between two image points at the subject distance.</summary>
    public double DistanceBetween(PixelPoint first, PixelPoint second)
    {
        var dx = first.X - second.X;
        var dy = first.Y - second.Y;
        return LengthMeters(Math.Sqrt((dx * dx) + (dy * dy)));
    }

    private static void Require(double value, string name)
    {
        if (value <= 0 || double.IsNaN(value) || double.IsInfinity(value))
        {
            throw new ArgumentOutOfRangeException(name, value, "Camera parameters must be positive and finite.");
        }
    }
}
