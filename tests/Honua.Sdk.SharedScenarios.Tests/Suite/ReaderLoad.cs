namespace Honua.Sdk.SharedScenarios.Tests.Suite;

/// <summary>Tells a file reader that is not there from one that failed on the file.</summary>
internal static class ReaderLoad
{
    /// <summary>Whether the error, or one that it reports, is about an assembly, a type or a native library that did not load.</summary>
    public static bool Failed(Exception? error)
    {
        for (var cause = error; cause is not null; cause = cause.InnerException)
        {
            if (cause is TypeLoadException or TypeInitializationException or BadImageFormatException
                or FileLoadException or FileNotFoundException)
            {
                return true;
            }
        }

        return false;
    }
}
