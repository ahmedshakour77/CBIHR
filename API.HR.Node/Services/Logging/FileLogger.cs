using System.Collections.Concurrent;
using System.Text;

namespace API.HR.Node.Services.Logging;

public class FileLoggerOptions
{
    public string LogDirectory { get; set; } = "logs";
    public string FilePrefix { get; set; } = "app-log-";
    public int RetainDays { get; set; } = 30;
}

[ProviderAlias("File")]
public sealed class FileLoggerProvider : ILoggerProvider
{
    private readonly FileLoggerOptions _options;
    private readonly ConcurrentDictionary<string, FileLogger> _loggers = new();
    private readonly BlockingCollection<string> _entryQueue = new(10000);
    private readonly Task _processTask;
    private readonly CancellationTokenSource _cts = new();

    public FileLoggerProvider(FileLoggerOptions options)
    {
        _options = options;

        if (!Directory.Exists(_options.LogDirectory))
        {
            Directory.CreateDirectory(_options.LogDirectory);
        }

        _processTask = Task.Run(ProcessQueueAsync);
    }

    public ILogger CreateLogger(string categoryName)
    {
        return _loggers.GetOrAdd(categoryName, name => new FileLogger(name, this));
    }

    private long _droppedEntries;

    /// <summary>
    /// P0-09 (SEC-LOG-02): entries are no longer silently lost. Warnings and above wait
    /// briefly for queue space; anything still dropped is counted and reported in the
    /// log itself, so a gap is visible to reviewers.
    /// </summary>
    internal void WriteLog(string formattedEntry, LogLevel level = LogLevel.Information)
    {
        if (_entryQueue.IsAddingCompleted)
        {
            return;
        }

        try
        {
            var accepted = level >= LogLevel.Warning
                ? _entryQueue.TryAdd(formattedEntry, 250)
                : _entryQueue.TryAdd(formattedEntry);
            if (!accepted)
            {
                Interlocked.Increment(ref _droppedEntries);
            }
        }
        catch (InvalidOperationException)
        {
            // Adding completed during shutdown.
        }
    }

    private async Task ProcessQueueAsync()
    {
        var batch = new StringBuilder();
        string? lastPruneDate = null;
        string? pending = null;
        var failures = 0;

        // Runs until CompleteAdding() was called AND the queue is drained (shutdown flush).
        while (!_entryQueue.IsCompleted)
        {
            try
            {
                if (pending is null)
                {
                    if (!_entryQueue.TryTake(out var entry, 100))
                    {
                        continue;
                    }

                    // Drain whatever else is queued and write it in one append,
                    // instead of opening and closing the file once per line.
                    batch.Clear().Append(entry).Append(Environment.NewLine);
                    while (batch.Length < 256 * 1024 && _entryQueue.TryTake(out var next))
                    {
                        batch.Append(next).Append(Environment.NewLine);
                    }

                    var dropped = Interlocked.Exchange(ref _droppedEntries, 0);
                    if (dropped > 0)
                    {
                        batch.Append($"[{DateTimeOffset.UtcNow:yyyy-MM-dd HH:mm:ss.fff zzz}] [Warning] [FileLogger] {dropped} log entries were dropped because the log queue was full.")
                             .Append(Environment.NewLine);
                    }

                    pending = batch.ToString();
                }

                var dateStr = DateTime.UtcNow.ToString("yyyy-MM-dd");
                var fileName = $"{_options.FilePrefix}{dateStr}.log";
                var filePath = Path.Combine(_options.LogDirectory, fileName);

                await File.AppendAllTextAsync(filePath, pending, Encoding.UTF8);
                pending = null;
                failures = 0;

                if (lastPruneDate != dateStr)
                {
                    lastPruneDate = dateStr;
                    PruneOldFiles();
                }
            }
            catch
            {
                // I/O failure (locked file, full disk): retry the same batch a few times
                // instead of discarding it, then give up on that batch only.
                if (++failures >= 5)
                {
                    pending = null;
                    failures = 0;
                    Interlocked.Increment(ref _droppedEntries);
                }
                else
                {
                    await Task.Delay(200);
                }
            }
        }
    }

    /// <summary>Deletes log files older than RetainDays; runs once per day, on the first write.</summary>
    private void PruneOldFiles()
    {
        if (_options.RetainDays <= 0) return;

        var cutoff = DateTime.UtcNow.AddDays(-_options.RetainDays);
        foreach (var file in Directory.EnumerateFiles(_options.LogDirectory, _options.FilePrefix + "*.log"))
        {
            try
            {
                if (File.GetLastWriteTimeUtc(file) < cutoff) File.Delete(file);
            }
            catch
            {
                // A locked or vanished file is retried tomorrow.
            }
        }
    }

    public void Dispose()
    {
        // Flush on shutdown: stop accepting, let the writer drain the queue, then stop.
        _entryQueue.CompleteAdding();
        try
        {
            _processTask.Wait(TimeSpan.FromSeconds(5));
        }
        catch { }
        _cts.Cancel();
        _cts.Dispose();
        _entryQueue.Dispose();
        _loggers.Clear();
    }
}

public sealed class FileLogger : ILogger
{
    private readonly string _categoryName;
    private readonly FileLoggerProvider _provider;

    public FileLogger(string categoryName, FileLoggerProvider provider)
    {
        _categoryName = categoryName;
        _provider = provider;
    }

    public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

    public bool IsEnabled(LogLevel logLevel) => logLevel != LogLevel.None;

    public void Log<TState>(
        LogLevel logLevel,
        EventId eventId,
        TState state,
        Exception? exception,
        Func<TState, Exception?, string> formatter)
    {
        if (!IsEnabled(logLevel)) return;

        var message = formatter(state, exception);
        if (string.IsNullOrEmpty(message) && exception == null) return;

        var timestamp = DateTimeOffset.UtcNow.ToString("yyyy-MM-dd HH:mm:ss.fff zzz");

        // P0-09 (SEC-LOG-01): correlation. The W3C trace id links every line of one
        // request (and the trace id returned to clients in safe error messages).
        var traceId = System.Diagnostics.Activity.Current?.TraceId.ToString() ?? "-";

        // Log-injection prevention: user-controlled text inside the message cannot start
        // a new, forged log line (CR/LF and control characters are escaped).
        var safeMessage = LogSanitizer.ForLog(message, 16_384);

        var sb = new StringBuilder();
        sb.Append($"[{timestamp}] [{logLevel}] [trace:{traceId}] [{_categoryName}] {safeMessage}");

        if (exception != null)
        {
            sb.AppendLine();
            sb.Append($"  Exception: {exception.GetType().FullName}: {LogSanitizer.ForLog(exception.Message, 4096)}");
            sb.AppendLine();
            sb.Append($"  StackTrace: {exception.StackTrace}");
        }

        _provider.WriteLog(sb.ToString(), logLevel);
    }
}

public static class FileLoggerExtensions
{
    public static ILoggingBuilder AddFileLogger(this ILoggingBuilder builder, Action<FileLoggerOptions>? configure = null)
    {
        var options = new FileLoggerOptions();
        configure?.Invoke(options);

        builder.Services.AddSingleton<ILoggerProvider>(new FileLoggerProvider(options));
        return builder;
    }
}
