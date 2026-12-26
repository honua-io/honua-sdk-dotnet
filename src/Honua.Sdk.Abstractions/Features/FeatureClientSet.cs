// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

namespace Honua.Sdk.Abstractions.Features;

internal sealed class FeatureClientSet<TClient>(IEnumerable<TClient> clients, Func<TClient, string> getProviderName)
    where TClient : class
{
    private readonly TClient[] _clients = clients.Where(client => client is not IHonuaFeatureGateway).ToArray();

    public IReadOnlyList<TClient> All => _clients;

    public TClient GetFor(FeatureSource source)
    {
        var clientsByProtocol = GetCandidates(source).ToLookup(GetProtocol);
        return clientsByProtocol.Count == 1
            ? clientsByProtocol.Single().Last()
            : throw new HonuaConfigurationException(
                $"The source can be served by {string.Join(" or ", clientsByProtocol.Select(clients => $"'{clients.Key}'"))}. " +
                $"Set {nameof(FeatureSource)}.{nameof(FeatureSource.Protocol)} to choose one.");
    }

    public IReadOnlyList<TClient> GetCandidates(FeatureSource source)
    {
        var protocols = GetPossibleProtocols(source);
        var candidates = protocols.Count == 0
            ? _clients
            : _clients.Where(client => protocols.Contains(GetProtocol(client))).ToArray();
        return candidates.Length > 0
            ? candidates
            : throw new HonuaConfigurationException(
                $"No {typeof(TClient).Name} is registered for {DescribeProtocols(protocols)}. " +
                $"Register the client of the source's protocol.{DescribeRegistered()}");
    }

    private string DescribeRegistered()
    {
        var available = _clients.Select(GetProtocol).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray();
        return available.Length == 0
            ? string.Empty
            : $" Registered: {string.Join(", ", available.Select(static protocol => $"'{protocol}'"))}.";
    }

    private static HashSet<string> GetPossibleProtocols(FeatureSource source)
    {
        if (!string.IsNullOrWhiteSpace(source.Protocol))
        {
            return [FeatureProtocolIds.Normalize(source.Protocol)];
        }

        HashSet<string> protocols = [];
        if (!string.IsNullOrWhiteSpace(source.CollectionId))
        {
            protocols.Add(FeatureProtocolIds.OgcFeatures);
        }

        if (!string.IsNullOrWhiteSpace(source.TypeName))
        {
            protocols.Add(FeatureProtocolIds.Wfs);
        }

        if (!string.IsNullOrWhiteSpace(source.ServiceId))
        {
            protocols.UnionWith([FeatureProtocolIds.Grpc, FeatureProtocolIds.GeoServicesFeatureService]);
        }

        return protocols;
    }

    private static string DescribeProtocols(HashSet<string> protocols)
        => protocols.Count == 0
            ? "any protocol"
            : $"protocol {string.Join(" or ", protocols.Select(protocol => $"'{protocol}'"))}";

    private string GetProtocol(TClient client) => FeatureProtocolIds.Normalize(getProviderName(client));
}
