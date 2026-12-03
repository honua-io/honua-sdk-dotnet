// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.OgcFeatures.Wfs.Models;

namespace Honua.Sdk.OgcFeatures.Wfs;

/// <summary>Additive WFS 2.0 Transaction (WFS-T) client interface supporting Insert, Update, and Delete.</summary>
public interface IHonuaWfsTransactionClient : IHonuaWfsClient
{
    /// <summary>Executes a typed WFS-T 2.0 transaction containing Insert, Update, and Delete operations.</summary>
    Task<WfsTransactionResponse> TransactionAsync(
        WfsTransactionRequest request,
        CancellationToken cancellationToken = default);

    /// <summary>Submits a raw WFS-T XML transaction payload and parses the server's <c>TransactionResponse</c>.</summary>
    Task<WfsTransactionResponse> SendRawTransactionAsync(
        string transactionXml,
        CancellationToken cancellationToken = default);
}
