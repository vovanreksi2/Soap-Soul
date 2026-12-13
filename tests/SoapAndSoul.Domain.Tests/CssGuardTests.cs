using System.Text.RegularExpressions;

namespace SoapAndSoul.Domain.Tests;

/// <summary>
/// Keeps the line colours honest (docs/changes/line-colours-audit.md): no raw colour literal in app.css outside the token
/// blocks, and no oklch mix of a colour with an opaque neutral (the hue would be dragged to the neutral's).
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

    [Fact]
    public void When_app_css_is_read_Then_it_has_no_raw_colour_literal_outside_the_allowlist()
    {
        var literal = new Regex(@"#[0-9a-fA-F]{3,8}\b|\b(rgba?|hsla?)\(");
        var css = Regex.Replace(AppCss(), @"/\*.*?\*/", m => Regex.Replace(m.Value, @"[^\n]", " "), RegexOptions.Singleline);
        var offenders = css.Split('\n')
            .Select((text, i) => (text, n: i + 1))
            .Where(x => literal.IsMatch(x.text) && !Allowed(x.text))
            .Select(x => $"{x.n}: {x.text.Trim()}")
            .ToList();

        Assert.True(offenders.Count == 0, "Raw colour literals in app.css (use a token):\n" + string.Join("\n", offenders));
    }

    [Fact]
    public void When_app_css_is_read_Then_no_oklch_mix_uses_an_opaque_neutral()
    {
        var mix = new Regex(@"color-mix\(in oklch[^()]*(\([^()]*\))?[^()]*var\(--color-(surface|bg|neutral-\d+)\)");
        var offenders = AppCss().Split('\n')
            .Select((text, i) => (text, n: i + 1))
            .Where(x => mix.IsMatch(x.text))
            .Select(x => $"{x.n}: {x.text.Trim()}")
            .ToList();

        Assert.True(offenders.Count == 0, "color-mix(in oklch, ...) with an opaque neutral drags the hue to the neutral's:\n" + string.Join("\n", offenders));
    }
}
