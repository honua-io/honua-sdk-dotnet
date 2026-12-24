// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

namespace Honua.Sdk.Abstractions.Http;

// Ends when its time is over or when the caller cancels.
internal sealed class RequestWait : IDisposable
{
    private readonly CancellationTokenSource _end;
    private readonly CancellationTokenRegistration _caller;

    public RequestWait(TimeSpan limit, TimeProvider clock, CancellationToken callerToken)
    {
        _end = new CancellationTokenSource(limit, clock);
        _caller = callerToken.UnsafeRegister(static end => ((CancellationTokenSource)end!).Cancel(), _end);
    }

    public CancellationToken Token => _end.Token;

    public bool IsCancellationRequested => _end.IsCancellationRequested;

    public void Dispose()
    {
        _caller.Dispose();
        _end.Dispose();
    }
}
