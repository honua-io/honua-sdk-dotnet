// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Collections.Concurrent;
using Honua.Sdk.Abstractions.Features;
using Honua.Sdk.GeoServices.FeatureServer.Models;

namespace Honua.Sdk.GeoServices.FeatureServer;

/// <summary>HTTP client implementation for the Honua FeatureServer (GeoServices) read, query, edit, and attachment API.</summary>
public sealed partial class HonuaFeatureServerClient :
    IHonuaFeatureServerClient,
    IHonuaFeatureServerEditClient,
    IHonuaFeatureQueryClient,
    IHonuaFeatureEditClient,
    IHonuaFeatureDescriptorClient,
    IHonuaFeatureAttachmentClient
{
    private const int PostFallbackThreshold = 2000;
    private const int MaxAutoPages = 100;

    private static readonly FeatureEditCapabilities ProviderEditCapabilities = new()
    {
        SupportsAdds = true,
        SupportsUpdates = true,
        SupportsDeletes = true,
        SupportsRollbackOnFailure = true,
        NativeSurface = "GeoServices FeatureServer applyEdits"
    };

    private static readonly FeatureAttachmentCapabilities ProviderAttachmentCapabilities = new()
    {
        SupportsList = true,
        SupportsDownload = true,
        SupportsAdd = true,
        SupportsUpdate = true,
        SupportsDelete = true,
        NativeSurface = "GeoServices FeatureServer attachments"
    };

    private static readonly FeatureQueryCapabilities ProviderQueryCapabilities = new()
    {
        SupportsTimeFilter = true,
        SupportsStatistics = true,
        SupportsGroupBy = true,
        SupportsHaving = true,
        NativeSurface = "GeoServices FeatureServer query"
    };

    private readonly HttpClient _http;
    private readonly Uri? _rootAddress;
    private readonly string _servicesPath;
    private readonly string _serviceTypeSegment;
    private readonly long _maxResponseBytes;
    private readonly ConcurrentDictionary<(string ServiceId, int LayerId), string> _objectIdFieldCache = new();

    /// <summary>Initializes a new instance addressing the default FeatureServer service root and response size ceiling.</summary>
    public HonuaFeatureServerClient(HttpClient httpClient)
        : this(httpClient, new HonuaFeatureServerClientOptions())
    {
    }

    /// <summary>Creates a client for an arbitrary GeoServices REST service root (path prefix, foldered service ids, FeatureServer or MapServer).</summary>
    public HonuaFeatureServerClient(HttpClient httpClient, HonuaFeatureServerClientOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(options.MaxResponseBytes, 0L, nameof(options));
        if (options.RootAddress is { IsAbsoluteUri: false })
        {
            throw new ArgumentException("HonuaFeatureServerClientOptions.RootAddress must be an absolute URI.", nameof(options));
        }

        if (!Enum.IsDefined(options.ServiceType))
        {
            throw new ArgumentException($"Unsupported GeoServices REST service type '{options.ServiceType}'.", nameof(options));
        }

        _http = httpClient;
        _rootAddress = options.RootAddress;
        _servicesPath = (options.ServicesPath ?? string.Empty).Trim('/');
        _serviceTypeSegment = options.ServiceType.ToString();
        _maxResponseBytes = options.MaxResponseBytes;
    }

    /// <summary>Gets the provider identifier for this FeatureServer client.</summary>
    public string ProviderName => "geoservices-featureserver";

    /// <summary>Gets the provider-level edit capabilities.</summary>
    public FeatureEditCapabilities EditCapabilities => ProviderEditCapabilities;

    /// <summary>Gets the provider-level attachment capabilities.</summary>
    public FeatureAttachmentCapabilities AttachmentCapabilities => ProviderAttachmentCapabilities;

    /// <summary>Gets the provider-level query capabilities.</summary>
    public FeatureQueryCapabilities QueryCapabilities => ProviderQueryCapabilities;

    private string ServicePath(string serviceId)
    {
        var segments = serviceId.Split('/');
        if (!AreValidServiceIdSegments(segments))
        {
            throw new ArgumentException(
                "A service id must be one or more non-empty folder/name segments without '.' or '..'.",
                nameof(serviceId));
        }

        var escapedServiceId = string.Join('/', segments.Select(segment => Honua.Sdk.Abstractions.HonuaPathSegment.Escape(segment, nameof(serviceId))));
        return _servicesPath.Length == 0
            ? $"{escapedServiceId}/{_serviceTypeSegment}"
            : $"{_servicesPath}/{escapedServiceId}/{_serviceTypeSegment}";
    }

    internal static bool AreValidServiceIdSegments(IReadOnlyList<string> segments) =>
        segments.Count > 0 &&
        segments.All(segment => !string.IsNullOrWhiteSpace(segment) && segment is not "." and not "..");
}
