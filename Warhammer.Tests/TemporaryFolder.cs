namespace Warhammer.Tests;

/// <summary>An empty folder that is deleted when the test is done with it.</summary>
internal sealed class TemporaryFolder : IDisposable
{
    public string Path { get; } = Directory.CreateTempSubdirectory("warhammer-tests-").FullName;

    public void Dispose()
    {
        Directory.Delete(Path, recursive: true);
    }
}
