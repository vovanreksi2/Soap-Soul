using System.Text.RegularExpressions;

namespace SoapAndSoul.Domain.Text;

/// <summary>The one way the name rules (colours, materials) build their regexes: stems at the start of a word, case-insensitive, with a match timeout.</summary>
public static class WordStems
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(1);

    /// <param name="stems">Alternatives such as <c>"пластик|силікон"</c>.</param>
    public static Regex Create(string stems) =>
        new(@"(?<!\w)(?:" + stems + ")", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, Timeout);
}
