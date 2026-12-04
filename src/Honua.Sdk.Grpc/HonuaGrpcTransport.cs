// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

namespace Honua.Sdk.Grpc;

/// <summary>Wire transport the gRPC clients use: <see cref="Automatic"/> picks gRPC-Web for HTTPS addresses and native gRPC for HTTP addresses.</summary>
public enum HonuaGrpcTransport
{
    /// <summary>gRPC-Web for <c>https</c> addresses (the standard deployment edge carries only gRPC-Web); native gRPC for <c>http</c> addresses (the dedicated HTTP/2 cleartext listener).</summary>
    Automatic = 0,

    /// <summary>Native gRPC over HTTP/2; needs an endpoint that serves HTTP/2 end to end.</summary>
    Native = 1,

    /// <summary>gRPC-Web over HTTP/1.1 or later; supports unary and server-streaming calls but not client or bidirectional streaming.</summary>
    GrpcWeb = 2,
}
