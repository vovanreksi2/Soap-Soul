namespace SoapAndSoul.Domain.Tests;

/// <summary>
/// CLAUDE.md is loaded whole into every Claude Code session, so it holds only the most critical rules and links;
/// details live in <c>docs/</c> (index: <c>docs/README.md</c>).
/// </summary>
public sealed class ClaudeMdTests
{
    private const int MaxBytes = 10 * 1024;

    [Fact]
    public void When_ClaudeMd_is_read_Then_it_is_under_10_KB()
    {
        var size = new FileInfo(Path.Combine(RepositoryRoot(), "CLAUDE.md")).Length;

        Assert.True(size <= MaxBytes,
            $"CLAUDE.md is {size} bytes, over the {MaxBytes} byte limit. It is loaded whole into every session and holds only " +
            "the most critical rules: move details into docs/ (see docs/README.md) and leave a one-line link in CLAUDE.md.");
    }

    private static string RepositoryRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
            if (File.Exists(Path.Combine(dir.FullName, "SoapAndSoul.slnx"))) return dir.FullName;
        throw new InvalidOperationException("SoapAndSoul.slnx not found above the test directory.");
    }
}
