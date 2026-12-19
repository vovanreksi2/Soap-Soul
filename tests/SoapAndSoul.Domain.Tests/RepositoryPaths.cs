namespace SoapAndSoul.Domain.Tests;

/// <summary>Finds the repository root (the folder with <c>SoapAndSoul.slnx</c>) for tests that read files from it.</summary>
internal static class RepositoryPaths
{
    public static string Root()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
            if (File.Exists(Path.Combine(dir.FullName, "SoapAndSoul.slnx"))) return dir.FullName;
        throw new InvalidOperationException("SoapAndSoul.slnx not found above the test directory.");
    }
}
