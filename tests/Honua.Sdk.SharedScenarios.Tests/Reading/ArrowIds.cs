using Apache.Arrow;

namespace Honua.Sdk.SharedScenarios.Tests.Reading;

internal static class ArrowIds
{
    private static readonly string[] IdColumns = ["objectid", "id"];

    public static async IAsyncEnumerable<long> ReadAsync(IAsyncEnumerable<RecordBatch> batches)
    {
        await foreach (var batch in batches.ConfigureAwait(false))
        {
            using (batch)
            {
                var column = IdColumns.FirstOrDefault(name => batch.Schema.GetFieldIndex(name) >= 0)
                    ?? throw new InvalidOperationException(
                        $"The table has no id column. It has {string.Join(", ", batch.Schema.FieldsList.Select(field => field.Name))}.");
                var ids = batch.Column(column);
                for (var row = 0; row < batch.Length; row++)
                {
                    yield return ValueAt(ids, row);
                }
            }
        }
    }

    private static long ValueAt(IArrowArray column, int row) => column switch
    {
        Int64Array numbers => numbers.GetValue(row)!.Value,
        Int32Array numbers => numbers.GetValue(row)!.Value,
        StringArray texts => long.Parse(texts.GetString(row), CultureInfo.InvariantCulture),
        _ => throw new InvalidOperationException($"The id column has the type {column.Data.DataType.Name}.")
    };
}
