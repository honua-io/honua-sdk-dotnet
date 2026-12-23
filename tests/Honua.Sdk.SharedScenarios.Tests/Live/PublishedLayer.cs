using Honua.Sdk.SharedScenarios.Tests.Suite;

namespace Honua.Sdk.SharedScenarios.Tests.Live;

/// <summary>One layer under the names that each protocol gives it.</summary>
internal sealed record PublishedLayer(string Service, string Name, int CollectionId)
{
    /// <summary>The position of the layer in its service.</summary>
    public required int LayerId { get; init; }

    public static PublishedLayer Points50K { get; } = Seeded("points_50k", ConformanceLayers.Points50K);

    public static PublishedLayer Editable { get; } = Seeded("editable", ConformanceLayers.Editable);

    public static PublishedLayer Replica { get; } = Seeded("replica", ConformanceLayers.Replica);

    public FeatureSource SourceFor(string protocol) => LocatorFor(protocol) switch
    {
        { CollectionId: { } collection } => new FeatureSource { Protocol = protocol, CollectionId = collection },
        { TypeName: { } type } => new FeatureSource { Protocol = protocol, TypeName = type },
        var locator => new FeatureSource { Protocol = protocol, ServiceId = locator.ServiceId, LayerId = locator.LayerId }
    };

    public SourceLocator LocatorFor(string protocol) => protocol switch
    {
        FeatureProtocolIds.OgcFeatures => new SourceLocator { CollectionId = CollectionId.ToString(CultureInfo.InvariantCulture) },
        FeatureProtocolIds.Wfs => new SourceLocator { TypeName = $"{Service}:{Name}" },
        _ => new SourceLocator { ServiceId = Service, LayerId = LayerId }
    };

    private static PublishedLayer Seeded(string name, int id) => new(ConformanceLayers.Service, name, id) { LayerId = id };
}
