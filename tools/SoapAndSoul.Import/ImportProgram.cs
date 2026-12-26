using System.Text;

namespace SoapAndSoul.Import;

/// <summary>The commands of the wrapper <c>tools/import-azure-sql.sh</c> (how to run it: <c>docs/deploy/azure.md</c>).</summary>
internal static class ImportProgram
{
    private const string Help = """
        snapshot <server> <database> <old.db>               copies the old Azure SQL database into a new SQLite file (reads only)
        merge <old.db> <soap.db> <merged.db> <report.txt>   writes soap.db plus the old data into a new file, with a report
        """;

    private static async Task<int> Main(string[] args)
    {
        Console.OutputEncoding = Encoding.UTF8;
        try
        {
            switch (args)
            {
                case ["snapshot", var server, var database, var target]:
                    await using (var source = await AzureSqlSource.OpenAsync(server, database, Console.Out))
                        await Snapshot.CreateAsync(source, target, Console.Out);
                    return 0;
                case ["merge", var old, var current, var merged, var report]:
                    var plan = await Merge.RunAsync(old, current, merged);
                    await File.WriteAllTextAsync(report, Report.Full(plan));
                    Console.Write(Report.Summary(plan));
                    return 0;
                default:
                    throw new ImportException(Help, ImportException.Usage);
            }
        }
        catch (ImportException e)
        {
            Console.Error.WriteLine(e.Message);
            return e.ExitCode;
        }
        catch (Exception e)
        {
            Console.Error.WriteLine(e);
            return ImportException.Failed;
        }
    }
}
