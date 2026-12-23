using Honua.Sdk.SharedScenarios.Tests.Suite;
using NtsGeometry = NetTopologySuite.Geometries.Geometry;

namespace Honua.Sdk.SharedScenarios.Tests.Reading;

internal sealed record LayerName(long Id, string Name);

internal sealed record CategoryTotal(string Category, long Count, long AmountSum);

internal sealed record LayerTotals(long Count, long AmountSum);

/// <summary>What a scenario asks of a layer, in terms of one transport's public API.</summary>
internal abstract class LayerReader
{
    /// <summary>The name that orders rows by object id.</summary>
    public abstract string ObjectIdOrder { get; }

    /// <summary>The filter that keeps rows whose field has the value.</summary>
    public virtual string Equal(string field, object value)
        => value is string text ? $"{field} = '{text}'" : string.Create(CultureInfo.InvariantCulture, $"{field} = {value}");

    /// <summary>Reads every matching row with the call an application uses for that.</summary>
    public abstract Task<FeatureQueryResult> CollectAsync(int layer, SourceQuery query, CancellationToken cancellationToken);

    /// <summary>Reads matching rows page by page.</summary>
    public abstract IAsyncEnumerable<FeatureQueryResult> StreamAsync(
        int layer, SourceQuery query, CancellationToken cancellationToken);

    /// <summary>Reads matching rows with a page size that the caller sets.</summary>
    public abstract IAsyncEnumerable<FeatureQueryResult> StreamAsync(
        int layer, PagedQuery query, CancellationToken cancellationToken);

    /// <summary>Reads the ids of every row from the SDK's columnar tables.</summary>
    public virtual IAsyncEnumerable<long> TableIdsAsync(int layer, CancellationToken cancellationToken)
        => throw Missing("a table read");

    public abstract Task<long> CountAsync(int layer, string? where, CancellationToken cancellationToken);

    public virtual Task<LayerTotals> TotalAsync(int layer, string? where, CancellationToken cancellationToken)
        => throw Missing("a sum");

    public virtual Task<IReadOnlyList<CategoryTotal>> TotalsByCategoryAsync(int layer, CancellationToken cancellationToken)
        => throw Missing("a grouped sum");

    public abstract NtsGeometry ReadGeometry(JsonElement geometry);

    /// <summary>The query for rows that intersect a GeoJSON polygon in EPSG:4326.</summary>
    public abstract SourceQuery Intersecting(JsonElement polygon);

    public abstract Task<IReadOnlyList<LayerName>> ListLayersAsync(CancellationToken cancellationToken);

    public virtual Task OpenByNameAsync(string layerName, CancellationToken cancellationToken)
        => throw Missing("a way to open a layer by its name");

    /// <summary>Opens a download of matching rows, or returns null when the transport has none.</summary>
    public virtual Task<Stream?> DownloadAsync(int layer, string? where, CancellationToken cancellationToken)
        => Task.FromResult<Stream?>(null);

    public abstract Task<FeatureEditResponse> EditAsync(
        int layer, FeatureEditRequest request, CancellationToken cancellationToken);

    /// <summary>The edit that sets one field and leaves the others as they are.</summary>
    public virtual FeatureEditRequest Setting(long objectId, string field, string value) => new()
    {
        RollbackOnFailure = false,
        Updates = [new FeatureEditFeature { ObjectId = objectId, Attributes = Json.Fields((field, value)) }]
    };

    protected static MissingSdkCapabilityException Missing(string capability)
        => new($"The SDK has no public call for {capability} on this transport.");
}

/// <summary>A query together with the number of rows that a page should have.</summary>
internal sealed record PagedQuery(int PageSize)
{
    public string? OrderBy { get; init; }
}

internal static class Json
{
    public static JsonElement From<T>(T value) => JsonSerializer.SerializeToElement(value);

    public static IReadOnlyDictionary<string, JsonElement> Fields(params (string Name, object? Value)[] fields)
        => fields.ToDictionary(field => field.Name, field => From(field.Value));

    /// <summary>The text of a number that a transport sends as a number or as text.</summary>
    public static string NumberText(JsonElement value)
        => value.ValueKind == JsonValueKind.String ? value.GetString()! : value.GetRawText();

    /// <summary>The document in a column that a transport sends as an object or as text.</summary>
    public static JsonElement Document(JsonElement value)
        => value.ValueKind == JsonValueKind.String ? JsonSerializer.Deserialize<JsonElement>(value.GetString()!) : value;
}
