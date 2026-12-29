// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Reflection;
using System.Runtime.CompilerServices;
using Xunit;

namespace Honua.Sdk.MetaSmoke.Tests;

public sealed class SecretRecordTests
{
    private const string Secret = "canary-value";

    private static readonly string[] SecretNames =
        ["Password", "ClientSecret", "AccessToken", "BearerToken", "RefreshToken", "ConfirmationToken", "ApiKey", "Token"];

    [Fact]
    public void RecordsThatHoldSecrets_DoNotPrintThem()
    {
        var secrets = Directory.GetFiles(AppContext.BaseDirectory, "Honua.Sdk*.dll")
            .Where(path => !path.EndsWith(".Tests.dll", StringComparison.Ordinal))
            .SelectMany(path => Assembly.LoadFrom(path).GetExportedTypes())
            .Where(type => type.GetMethod("<Clone>$") is not null)
            .SelectMany(type => type.GetProperties())
            .Where(property => SecretNames.Contains(property.Name) && property.PropertyType == typeof(string))
            .ToArray();

        Assert.True(secrets.Length >= 20, $"Only {secrets.Length} secret properties were found.");
        Assert.All(secrets, property => Assert.DoesNotContain(Secret, Print(property), StringComparison.Ordinal));
    }

    private static string? Print(PropertyInfo property)
    {
        var record = RuntimeHelpers.GetUninitializedObject(property.DeclaringType!);
        property.SetValue(record, Secret);
        return record.ToString();
    }
}
