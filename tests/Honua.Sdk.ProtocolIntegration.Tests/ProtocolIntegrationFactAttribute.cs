namespace Honua.Sdk.ProtocolIntegration.Tests;

public enum ProtocolIntegrationRequiredFixture
{
    None,
    Routing,
    Realtime,
    Geocoding,
    Spec,
    Scene,
    SpecAndScene,
    FeatureServerEditEntitlement,
    Portal
}

[AttributeUsage(AttributeTargets.Method)]
public sealed class ProtocolIntegrationFactAttribute : FactAttribute
{
    public ProtocolIntegrationFactAttribute(
        bool destructive = false,
        ProtocolIntegrationRequiredFixture requiredFixture = ProtocolIntegrationRequiredFixture.None)
    {
        Destructive = destructive;
        RequiredFixture = requiredFixture;
        Skip = ProtocolIntegrationOptions.GetSkipReason(destructive);
        if (Skip is not null)
        {
            return;
        }

        var options = ProtocolIntegrationOptions.Load();
        Skip = requiredFixture switch
        {
            ProtocolIntegrationRequiredFixture.Routing when !options.HasRoutingFixture =>
                "Set HONUA_PROTOCOL_ROUTE_SERVICE_ID, HONUA_PROTOCOL_ROUTE_LAYER, HONUA_PROTOCOL_SERVICE_AREA_LAYER, and HONUA_PROTOCOL_CLOSEST_FACILITY_LAYER and all six routing fixture coordinate pairs to run routing protocol integration tests.",
            ProtocolIntegrationRequiredFixture.Realtime =>
                "Realtime server transport integration is pending the Honua Server realtime fixture.",
            ProtocolIntegrationRequiredFixture.Geocoding when !options.HasGeocodingFixture =>
                "Set HONUA_PROTOCOL_GEOCODE_TEXT, HONUA_PROTOCOL_REVERSE_GEOCODE_LATITUDE, and HONUA_PROTOCOL_REVERSE_GEOCODE_LONGITUDE to run geocoding tests.",
            ProtocolIntegrationRequiredFixture.Spec when string.IsNullOrWhiteSpace(options.SpecId) =>
                "Set HONUA_PROTOCOL_SPEC_ID to run Spec protocol integration tests.",
            ProtocolIntegrationRequiredFixture.Scene when string.IsNullOrWhiteSpace(options.SceneId) =>
                "Set HONUA_PROTOCOL_SCENE_ID to run Scenes protocol integration tests.",
            ProtocolIntegrationRequiredFixture.SpecAndScene when string.IsNullOrWhiteSpace(options.SpecId) =>
                "Set HONUA_PROTOCOL_SPEC_ID to run Spec protocol integration tests.",
            ProtocolIntegrationRequiredFixture.SpecAndScene when string.IsNullOrWhiteSpace(options.SceneId) =>
                "Set HONUA_PROTOCOL_SCENE_ID to run Scenes protocol integration tests.",
            ProtocolIntegrationRequiredFixture.FeatureServerEditEntitlement when !options.FeatureServerEditsSupported =>
                "The pinned candidate has no governed FeatureServer edit entitlement; see honua-sdk-dotnet#308.",
            ProtocolIntegrationRequiredFixture.Portal when !options.HasPortalFixture =>
                "Set HONUA_PROTOCOL_PORTAL_ENABLED=true (or HONUA_PROTOCOL_PORTAL_URL) against a server seeded with tests/seed/portal-compat.yaml to run Portal facade live tests.",
            _ => null
        };
    }

    public bool Destructive { get; }

    public ProtocolIntegrationRequiredFixture RequiredFixture { get; }
}
