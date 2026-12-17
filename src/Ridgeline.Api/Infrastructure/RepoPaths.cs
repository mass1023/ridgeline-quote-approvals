namespace Ridgeline.Api.Infrastructure;

public static class RepoPaths
{
    private const string SolutionFile = "Ridgeline.slnx";

    /// <summary>The folder that holds the solution file, or the current directory when run outside the repo.</summary>
    public static string Root { get; } = FindRoot();

    /// <summary>Resolves a relative path from the repo root; absolute paths are returned unchanged.</summary>
    public static string Resolve(string path) => Path.GetFullPath(path, Root);

    private static string FindRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            if (File.Exists(Path.Combine(dir.FullName, SolutionFile)))
            {
                return dir.FullName;
            }
        }

        return Directory.GetCurrentDirectory();
    }
}
