using System.Diagnostics;
using System.Runtime.CompilerServices;

namespace SoapAndSoul.Api.Tests;

/// <summary>#111: what can be checked of <c>tools/import-azure-sql.sh</c> without Azure.</summary>
public class ImportScriptTests
{
    private static string ScriptPath([CallerFilePath] string here = "") =>
        Path.GetFullPath(Path.Combine(Path.GetDirectoryName(here)!, "..", "..", "tools", "import-azure-sql.sh"));

    /// <summary>The lines that do something: no comments, continued lines joined.</summary>
    private static List<string> Commands() =>
        [.. File.ReadAllText(ScriptPath()).Replace("\\\n", " ").Split('\n').Select(l => l.Trim()).Where(l => !l.StartsWith('#'))];

    [UnixFact("bash may be missing on Windows.")]
    public void When_bash_reads_the_script_Then_its_syntax_is_valid()
    {
        using var bash = Process.Start(new ProcessStartInfo("bash", ["-n", ScriptPath()]) { RedirectStandardError = true })!;
        var errors = bash.StandardError.ReadToEnd();
        bash.WaitForExit();

        Assert.True(bash.ExitCode == 0, errors);
    }

    [Fact]
    public void When_the_script_deletes_in_azure_Then_it_is_only_its_own_firewall_rule()
    {
        var deletes = Commands().Where(l => l.Contains("az ", StringComparison.Ordinal) && (l.Contains(" delete ") || l.Contains(" purge "))).ToList();

        Assert.StartsWith("az sql server firewall-rule delete ", Assert.Single(deletes));
        Assert.Contains("-n \"$RULE\"", deletes[0]);
        Assert.DoesNotContain(Commands(), l => l.Contains("-X DELETE") || l.Contains("--request DELETE"));
    }

    [Fact]
    public void When_the_script_uses_a_token_Then_it_is_never_an_argument_of_a_program()
    {
        // The token is written by printf, which is part of bash, into a file or a pipe that curl reads the header from.
        Assert.All(Commands().Where(l => l.Contains("Bearer")), l => Assert.Contains("printf 'Authorization: Bearer %s", l));
        Assert.All(Commands().Where(l => l.Contains("curl ") && l.Contains("-H ")), l => Assert.Matches("-H (\"@\\$AUTH\"|@-)", l));
        Assert.DoesNotContain(Commands(), l => l.Contains("database.windows.net")); // the SQL token never passes through the script
    }
}
