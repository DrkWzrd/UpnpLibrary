namespace UpnpLibrary.Tests;

/// <summary>Locates and reads the third-party conformance fixtures (see <c>Fixtures/THIRD-PARTY-FIXTURES.md</c>).</summary>
internal static class FixtureHelper
{
    public static string Path(string relativePath)
    {
        string path = System.IO.Path.Combine(AppContext.BaseDirectory, "Fixtures", relativePath);
        return path;
    }

    public static string Read(string relativePath)
    {
        string path = Path(relativePath);
        return File.ReadAllText(path);
    }
}
