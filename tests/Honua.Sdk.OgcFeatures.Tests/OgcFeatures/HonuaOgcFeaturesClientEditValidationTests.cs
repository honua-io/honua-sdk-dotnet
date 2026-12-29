// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Abstractions.Features;
using Honua.Sdk.OgcFeatures.Tests.Fixtures;

namespace Honua.Sdk.OgcFeatures.Tests.OgcFeatures;

public sealed class HonuaOgcFeaturesClientEditValidationTests
{
    [Fact]
    public async Task ApplyEditsAsync_ValidateOnly_RejectsBeforeWrites()
    {
        var client = TestHelpers.CreateOgcFeaturesClient(_ => throw new InvalidOperationException("Unexpected HTTP request."));
        var request = new FeatureEditRequest
        {
            Source = new FeatureSource { CollectionId = "buildings" },
            ValidateOnly = true,
            RollbackOnFailure = false,
            Adds = [new FeatureEditFeature()],
            Updates = [new FeatureEditFeature { ObjectId = 1 }],
            DeleteObjectIds = [42],
        };

        await Assert.ThrowsAsync<NotSupportedException>(() => client.ApplyEditsAsync(request));
    }

    [Fact]
    public async Task ApplyEditsAsync_EditSession_IsRefusedBeforeWrites()
    {
        var client = TestHelpers.CreateOgcFeaturesClient(_ => throw new InvalidOperationException("Unexpected HTTP request."));

        await Assert.ThrowsAsync<NotSupportedException>(() => client.ApplyEditsAsync(new FeatureEditRequest
        {
            Source = new FeatureSource { CollectionId = "buildings" },
            RollbackOnFailure = false,
            Session = new FeatureEditSession { SessionId = "s", VersionName = "sprint" },
            DeleteObjectIds = [42],
        }));
    }
}
