// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

namespace Honua.Sdk.Field.Forms;

/// <summary>Minimum and maximum instance bounds for a repeatable form section.</summary>
public sealed record RepeatBounds(int? Min = null, int? Max = null);
