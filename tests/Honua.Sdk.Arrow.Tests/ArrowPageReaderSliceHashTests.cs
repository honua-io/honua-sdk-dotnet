// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Apache.Arrow;
using Apache.Arrow.Ipc;
using Apache.Arrow.Types;
using Xunit;

namespace Honua.Sdk.Arrow.Tests;

public sealed class ArrowPageReaderSliceHashTests
{
    [Fact]
    public void AppendBuffers_DistinctSlicesOfSameBackingBuffer_ProduceDifferentFingerprints()
    {
        var schema = new Schema.Builder().Field(f => f.Name("id").DataType(Int32Type.Default)).Build();
        var backing = new ArrowBuffer.Builder<int>().AppendRange([1, 2, 3, 4]).Build();
        var data1 = new ArrayData(Int32Type.Default, length: 2, nullCount: 0, offset: 0, buffers: [ArrowBuffer.Empty, backing]);
        var data2 = new ArrayData(Int32Type.Default, length: 2, nullCount: 0, offset: 2, buffers: [ArrowBuffer.Empty, backing]);

        using var batch1 = new RecordBatch(schema, [new Int32Array(data1)], length: 2);
        using var batch2 = new RecordBatch(schema, [new Int32Array(data2)], length: 2);

        Assert.NotEqual(
            InvokeFingerprint(batch1),
            InvokeFingerprint(batch2));
    }

    private static string InvokeFingerprint(RecordBatch batch)
    {
        var method = typeof(ArrowPageReader<object>).GetMethod(
            "Fingerprint",
            System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
        Assert.NotNull(method);
        return (string)method!.Invoke(null, [new[] { batch }])!;
    }
}
