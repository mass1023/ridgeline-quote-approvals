using Microsoft.Data.Sqlite;

namespace Ridgeline.Tests;

/// <summary>Keeps test databases and output files away from the real ones in the repo.</summary>
internal sealed class TemporaryFolder : IDisposable
{
    private readonly string _path = Directory.CreateTempSubdirectory("ridgeline-tests-").FullName;

    public string File(string name) => Path.Combine(_path, name);

    public void Dispose()
    {
        SqliteConnection.ClearAllPools(); // pooled connections keep the database file locked on Windows
        Directory.Delete(_path, recursive: true);
    }
}
