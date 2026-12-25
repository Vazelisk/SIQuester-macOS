using SIQuester.Model;

/// <summary>
/// Redirects the temporary folder of the whole test run.
/// </summary>
/// <remarks>
/// The editor keeps auto-saved packages in the system temporary folder and removes them when documents are closed.
/// Without this redirection tests could destroy auto-saves of the editor installed on the same computer.
/// </remarks>
[SetUpFixture]
public sealed class IsolatedTempFolder
{
    private static readonly string[] Variables = OperatingSystem.IsWindows() ? ["TMP", "TEMP"] : ["TMPDIR"];

    private readonly Dictionary<string, string?> _oldValues = [];
    private string? _folder;

    [OneTimeSetUp]
    public void Redirect()
    {
        _folder = Path.Combine(Path.GetTempPath(), "siquester-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_folder);

        foreach (var variable in Variables)
        {
            _oldValues[variable] = Environment.GetEnvironmentVariable(variable);
            Environment.SetEnvironmentVariable(variable, _folder);
        }

        EnsureIsolated();
    }

    [OneTimeTearDown]
    public void Restore()
    {
        foreach (var (variable, value) in _oldValues)
        {
            Environment.SetEnvironmentVariable(variable, value);
        }

        try
        {
            Directory.Delete(_folder!, true);
        }
        catch (Exception exc) when (exc is IOException or UnauthorizedAccessException)
        {
            // Files of not disposed documents can be still opened
        }
    }

    /// <summary>
    /// Stops the test if the temporary folder is not the isolated one.
    /// </summary>
    public static void EnsureIsolated()
    {
        if (!Path.GetTempPath().Contains("siquester-tests-", StringComparison.Ordinal))
        {
            throw new InvalidOperationException($"Tests must not use the real temporary folder {Path.GetTempPath()}{AppSettings.ProductName}");
        }
    }
}
