// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

namespace Honua.Sdk.Field.Forms;

/// <summary>Classifies portable form field types for capture, validation, and export.</summary>
public static class FormFieldTypes
{
    /// <summary>Returns whether a field type captures binary media rather than a scalar value.</summary>
    public static bool IsMedia(FormFieldType type)
        => type is FormFieldType.Photo or FormFieldType.Video or FormFieldType.Audio
            or FormFieldType.Signature or FormFieldType.Sketch or FormFieldType.File;
}
