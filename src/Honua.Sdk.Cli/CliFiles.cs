// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

namespace Honua.Sdk.Cli;

internal sealed class ContentTooLargeException : IOException
{
    public ContentTooLargeException()
    {
    }

    public ContentTooLargeException(string message)
        : base(message)
    {
    }

    public ContentTooLargeException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}

internal static class CliFiles
{
    internal const int MaxWorkbookBytes = 8 * 1024 * 1024;

    internal static async Task<byte[]> ReadBoundedAsync(string path, int maxBytes, CancellationToken cancellationToken)
    {
        FileStream stream = new(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        await using (stream.ConfigureAwait(false))
            return await ReadBoundedAsync(stream, maxBytes, cancellationToken).ConfigureAwait(false);
    }

    internal static async Task<byte[]> ReadBoundedAsync(Stream stream, int maxBytes, CancellationToken cancellationToken)
    {
        using MemoryStream buffer = new();
        byte[] chunk = new byte[81920];
        int read;
        while ((read = await stream.ReadAsync(chunk, cancellationToken).ConfigureAwait(false)) > 0)
        {
            if (buffer.Length + read > maxBytes)
                throw new ContentTooLargeException($"The content exceeds {maxBytes / (1024 * 1024)} MiB.");
            await buffer.WriteAsync(chunk.AsMemory(0, read), cancellationToken).ConfigureAwait(false);
        }
        return buffer.ToArray();
    }

    internal static string WriteAtomically(string path, ReadOnlySpan<byte> content, UnixFileMode? ownerOnly = null)
    {
        string destination = Path.GetFullPath(path);
        string directory = Path.GetDirectoryName(destination)
            ?? throw new IOException("The output directory could not be resolved.");
        Directory.CreateDirectory(directory);
        string temporary = Path.Combine(directory, $".{Path.GetFileName(destination)}.{Guid.NewGuid():N}.tmp");
        try
        {
            using (FileStream stream = OpenTempFile(temporary, ownerOnly))
            {
                stream.Write(content);
                stream.Flush(flushToDisk: true);
            }

            if (ownerOnly is not null && !OperatingSystem.IsWindows())
                File.SetUnixFileMode(temporary, ownerOnly.Value);
            File.Move(temporary, destination, overwrite: true);
            if (ownerOnly is not null && !OperatingSystem.IsWindows())
                File.SetUnixFileMode(destination, ownerOnly.Value);
            return destination;
        }
        finally
        {
            if (File.Exists(temporary))
                File.Delete(temporary);
        }
    }

    private static FileStream OpenTempFile(string path, UnixFileMode? ownerOnly)
    {
        if (ownerOnly is not null && !OperatingSystem.IsWindows())
        {
            return new FileStream(path, new FileStreamOptions
            {
                Mode = FileMode.CreateNew,
                Access = FileAccess.Write,
                Share = FileShare.None,
                UnixCreateMode = ownerOnly.Value,
            });
        }

        return new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
    }

    internal static string DefaultWorkbookName(string formId)
    {
        char[] invalid = Path.GetInvalidFileNameChars();
        string safe = new(formId.Select(c => invalid.Contains(c) || char.IsControl(c) || c is '.' or '\\' ? '_' : c).ToArray());
        return (safe.Trim('_').Length == 0 ? "form" : safe) + ".xlsx";
    }
}
