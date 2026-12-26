namespace SoapAndSoul.Import;

/// <summary>A reason to stop that the person running the import can act on: only its message is shown.</summary>
internal sealed class ImportException(string message, int exitCode = ImportException.Failed) : Exception(message)
{
    public const int Failed = 1;
    public const int Usage = 2;
    /// <summary>The copy of soap.db is damaged. A copy of a running app's file can be torn, so the wrapper downloads it again.</summary>
    public const int DamagedCopy = 3;

    public int ExitCode { get; } = exitCode;
}
