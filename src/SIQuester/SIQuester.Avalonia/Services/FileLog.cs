using Microsoft.Extensions.Logging;

namespace SIQuester.Mac.Services;

/// <summary>
/// Writes application log to daily files. Keeps the last <see cref="MaxFiles" /> files.
/// </summary>
internal static class FileLog
{
    private const int MaxFiles = 7;
    private static readonly System.Threading.Lock Sync = new();
    private static bool _isCleaned;

    public static string CurrentFile => Path.Combine(AppEnvironment.LogFolder, $"siquester-{DateTime.Now:yyyy-MM-dd}.log");

    public static void Write(string level, string source, string message)
    {
        if (string.IsNullOrEmpty(AppEnvironment.LogFolder))
        {
            return;
        }

        lock (Sync)
        {
            try
            {
                CleanUp();
                File.AppendAllText(CurrentFile, $"{DateTime.Now:HH:mm:ss.fff}|{level}|{source}|{message}{Environment.NewLine}");
            }
            catch (Exception)
            {
                // Logging must never break the editor
            }
        }
    }

    private static void CleanUp()
    {
        if (_isCleaned)
        {
            return;
        }

        _isCleaned = true;

        foreach (var file in Directory.EnumerateFiles(AppEnvironment.LogFolder, "siquester-*.log").OrderDescending().Skip(MaxFiles - 1).ToArray())
        {
            File.Delete(file);
        }
    }
}

/// <summary>
/// Provides loggers which write to <see cref="FileLog" />.
/// </summary>
internal sealed class FileLoggerProvider : ILoggerProvider
{
    public ILogger CreateLogger(string categoryName) => new FileLogger(categoryName);

    public void Dispose() { }

    private sealed class FileLogger(string category) : ILogger
    {
        private readonly LogLevel _minimumLevel =
            category.StartsWith("Microsoft.", StringComparison.Ordinal) || category.StartsWith("System.", StringComparison.Ordinal)
                ? LogLevel.Warning
                : LogLevel.Information;

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => logLevel >= _minimumLevel && logLevel != LogLevel.None;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            if (!IsEnabled(logLevel))
            {
                return;
            }

            var message = formatter(state, exception);
            FileLog.Write(logLevel.ToString(), category, exception == null ? message : $"{message}{Environment.NewLine}{exception}");
        }
    }
}
