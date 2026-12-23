namespace Honua.Sdk.SharedScenarios.Tests.Offline;

/// <summary>Offers only the edit call that sends no idempotency key.</summary>
internal sealed class UnkeyedEditClient(IHonuaFeatureEditClient client) : IHonuaFeatureEditClient
{
    public string ProviderName => client.ProviderName;

    public FeatureEditCapabilities EditCapabilities => client.EditCapabilities;

    public Task<FeatureEditResponse> ApplyEditsAsync(FeatureEditRequest request, CancellationToken cancellationToken = default)
        => client.ApplyEditsAsync(request, cancellationToken);
}
