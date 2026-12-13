using System.Text.RegularExpressions;

namespace SoapAndSoul.Domain.Tests;

/// <summary>
/// Keeps the line colours honest (docs/changes/line-colours-audit.md): no raw colour literal in app.css outside the token
/// blocks, a colour function (oklch, oklab, lab, lch, hwb, color) only in a token declaration, and no mix of a colour with an opaque neutral
/// in lch, oklab, hsl or oklch (the hue would be dragged to the neutral's).
/// </summary>
public sealed class CssGuardTests
{
    private static string AppCss()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            var path = Path.Combine(dir.FullName, "src", "SoapAndSoul.Client", "wwwroot", "css", "app.css");
            if (File.Exists(path)) return File.ReadAllText(path);
        }
        throw new InvalidOperationException("app.css not found above the test directory.");
    }

    // Lines that may hold a literal: the root token declarations (--color-*, --shade, and --lift whose black is a shadow, not a
    // colour that could follow a line), the brewing picture's tokens (--art-*, --app-*) and its scoped rules.
    private static bool Allowed(string line) =>
        Regex.IsMatch(line, @"^\s*--(color-[\w-]+|shade|lift|art-[\w-]+|app-[\w-]+)\s*:") || line.Contains(".brew-art");

    private static readonly Regex RawLiteral = new(@"(?<=:[^;{}]*[\s,(])#(?:[0-9a-fA-F]{3,4}|[0-9a-fA-F]{6}|[0-9a-fA-F]{8})(?![\w-])|\b(?:rgba?|hsla?)\(");
    private static readonly Regex Functional = new(@"\b(?:oklch|oklab|lab|lch|hwb|color)\(");
    private static readonly Regex TokenDeclaration = new(@"^\s*--[\w-]+\s*:");
    private static readonly Regex NeutralMix = new(@"color-mix\(in (?:oklch|lch|oklab|hsl)[^()]*(\([^()]*\))?[^()]*var\(--color-(surface|bg|neutral-\d+)\)");

    /// <summary>Comments blanked out, newlines kept so line numbers stay true.</summary>
    internal static string StripComments(string css) =>
        Regex.Replace(css, @"/\*.*?\*/", m => Regex.Replace(m.Value, @"[^\n]", " "), RegexOptions.Singleline);

    /// <summary>The offending lines of a stylesheet: raw literals outside the allowlist, a colour function in a rule, a mix with a neutral.</summary>
    internal static List<string> Scan(string css) =>
        StripComments(css).Split('\n')
            .Select((text, i) => (text, n: i + 1))
            .Where(x => (RawLiteral.IsMatch(x.text) && !Allowed(x.text))
                || (Functional.IsMatch(x.text) && !TokenDeclaration.IsMatch(x.text) && !Allowed(x.text))
                || NeutralMix.IsMatch(x.text))
            .Select(x => $"{x.n}: {x.text.Trim()}")
            .ToList();

    [Fact]
    public void When_app_css_is_read_Then_it_has_no_raw_colour_literal_colour_function_in_a_rule_or_neutral_mix()
    {
        var offenders = Scan(AppCss());
        Assert.True(offenders.Count == 0, "Raw colours in app.css (use a token declared in a token block):\n" + string.Join("\n", offenders));
    }

    [Theory]
    [InlineData(".a { background: oklch(0.3 0.05 var(--line-hue)); }", 1)]
    [InlineData(".a { background: linear-gradient(145deg, lab(30 5 5), red); }", 1)]
    [InlineData(".a { color: #abc; }", 1)]
    [InlineData(".a { color: hsl(10 20% 30%); }", 1)]
    [InlineData(".a { background: color-mix(in oklab, var(--line-c) 50%, var(--color-surface)); }", 1)]
    [InlineData("  --thumb-from: oklch(0.33 0.05 var(--line-hue));", 0)]
    [InlineData("#hourly-rate:focus { outline: 0; }", 0)]
    [InlineData("a:hover #sheet { color: red; }", 0)]
    [InlineData("/* .a { color: oklch(0.3 0.05 10); } */", 0)]
    public void When_a_stylesheet_is_scanned_Then_rule_level_colours_are_found_and_tokens_and_comments_are_not(string css, int expected) =>
        Assert.Equal(expected, Scan(css).Count);
}
