// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Field.Forms;
using Honua.Sdk.Field.Records;

namespace Honua.Sdk.Field.Migration;

/// <summary>Result of importing an external form schema and optional record export.</summary>
public sealed record MigratedForm(
    FormDefinition Form,
    IReadOnlyList<FieldRecord> Records,
    IReadOnlyList<string> Skipped);
