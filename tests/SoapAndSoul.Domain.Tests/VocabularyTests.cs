using System.Text.RegularExpressions;

namespace SoapAndSoul.Domain.Tests;

/// <summary>
/// Keeps retired UI words out of the app: the list lives in <c>docs/design/vocabulary.md</c> («Retired words»), so a word
/// retired there is checked here without touching this test.
/// </summary>
public sealed class VocabularyTests
{
    private static readonly string[] SourceExtensions = [".cs", ".razor", ".js", ".html"];

    [Fact]
    public void When_the_source_is_scanned_Then_no_retired_word_is_shown()
    {
        var root = RepositoryRoot();
        var retired = RetiredWords(root);
        Assert.NotEmpty(retired);

        var hits = (
            from file in SourceFiles(Path.Combine(root, "src"))
            let lines = File.ReadAllLines(file)
            from index in Enumerable.Range(0, lines.Length)
            from word in retired
            where lines[index].Contains(word, StringComparison.Ordinal)
            select $"{Path.GetRelativePath(root, file)}:{index + 1}: «{word}»").ToList();

        Assert.True(hits.Count == 0, "Retired words (docs/design/vocabulary.md):\n" + string.Join("\n", hits));
    }

    private static IReadOnlyList<string> RetiredWords(string root)
    {
        var text = File.ReadAllText(Path.Combine(root, "docs", "design", "vocabulary.md"));
        var match = Regex.Match(text, "<!-- retired:start -->(.*?)<!-- retired:end -->", RegexOptions.Singleline);
        Assert.True(match.Success, "vocabulary.md has no «Retired words» markers.");
        // Only the words before «→»: what follows is the replacement.
        return [.. match.Groups[1].Value.Split('\n')
            .Select(line => line.Split('→')[0])
            .SelectMany(left => Regex.Matches(left, "«([^»]+)»").Select(m => m.Groups[1].Value))
            .Distinct()];
    }

    private static IEnumerable<string> SourceFiles(string src) =>
        Directory.EnumerateFiles(src, "*", SearchOption.AllDirectories)
            .Where(f => SourceExtensions.Contains(Path.GetExtension(f)))
            .Where(f => !f.Split(Path.DirectorySeparatorChar).Any(part => part is "bin" or "obj" or "lib"));

    private static string RepositoryRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
            if (File.Exists(Path.Combine(dir.FullName, "SoapAndSoul.slnx"))) return dir.FullName;
        throw new InvalidOperationException("SoapAndSoul.slnx not found above the test directory.");
    }
}
