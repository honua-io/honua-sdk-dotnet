namespace Honua.Sdk.SharedScenarios.Tests.Offline;

/// <summary>A file with one JSON line for each change, which gives the same changes back after a restart.</summary>
internal sealed class ChangeLog<T>(string path)
{
    public IEnumerable<T> ReadAll()
        => File.Exists(path) ? File.ReadLines(path).Select(line => JsonSerializer.Deserialize<T>(line)!) : [];

    public void Append(params IEnumerable<T> changes)
        => File.AppendAllLines(path, changes.Select(change => JsonSerializer.Serialize(change)));
}
