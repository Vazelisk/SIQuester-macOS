using System.ComponentModel;
using System.Diagnostics;
using System.Text;

namespace SIQuester.Mac.Tools.Frames.Sources;

/// <summary>
/// Result of an external program.
/// </summary>
/// <param name="ExitCode">Exit code.</param>
/// <param name="Output">Standard output.</param>
/// <param name="Error">Text from the error output.</param>
internal sealed record ProcessResult(int ExitCode, byte[] Output, string Error);

/// <summary>
/// Runs external programs.
/// </summary>
internal interface IProcessRunner
{
    /// <summary>
    /// Runs a program without a shell and waits for its end.
    /// </summary>
    /// <param name="fileName">Path to the program.</param>
    /// <param name="arguments">Arguments. They are passed as is: names of files can contain any characters.</param>
    /// <param name="timeLimit">The program is stopped after this time.</param>
    /// <param name="cancellationToken">Stops the program.</param>
    /// <exception cref="TimeoutException">The program has not finished in time.</exception>
    /// <exception cref="Win32Exception">The program cannot be started.</exception>
    Task<ProcessResult> RunAsync(string fileName, IReadOnlyList<string> arguments, TimeSpan timeLimit, CancellationToken cancellationToken);
}

/// <inheritdoc />
internal sealed class ProcessRunner : IProcessRunner
{
    public async Task<ProcessResult> RunAsync(string fileName, IReadOnlyList<string> arguments, TimeSpan timeLimit, CancellationToken cancellationToken)
    {
        var startInfo = new ProcessStartInfo(fileName, arguments)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardErrorEncoding = Encoding.UTF8,
        };

        // Starting of a program can take noticeable time: the system checks it
        using var process = await Task.Run(() => Process.Start(startInfo), cancellationToken) ?? throw new InvalidOperationException(fileName);
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        limit.CancelAfter(timeLimit);

        try
        {
            process.StandardInput.Close(); // The program must not wait for an answer of the user

            using var output = new MemoryStream();
            var error = process.StandardError.ReadToEndAsync(limit.Token);
            await process.StandardOutput.BaseStream.CopyToAsync(output, limit.Token);
            var errorText = await error;
            await process.WaitForExitAsync(limit.Token);

            return new ProcessResult(process.ExitCode, output.ToArray(), errorText);
        }
        catch (OperationCanceledException)
        {
            Kill(process);
            cancellationToken.ThrowIfCancellationRequested();
            throw new TimeoutException($"{Path.GetFileName(fileName)}: {timeLimit}");
        }
        catch
        {
            Kill(process);
            throw;
        }
    }

    private static void Kill(Process process)
    {
        try
        {
            process.Kill(true);
        }
        catch (Exception exc) when (exc is InvalidOperationException or Win32Exception or NotSupportedException)
        {
            // It has already finished
        }
    }
}
