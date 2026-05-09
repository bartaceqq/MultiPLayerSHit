// ===========================================
// Logger.cs - Asynchronni logovani do souboru
// ===========================================

using System.Collections.Concurrent;

namespace MudGame;

public class Logger : IDisposable
{
    private readonly string _logFile;
    private readonly BlockingCollection<string> _queue = new();
    private readonly Task _writerTask;

    public Logger()
    {
        Directory.CreateDirectory("Logs");
        _logFile = Path.Combine("Logs", $"datacenter_mud_{DateTime.Now:yyyy-MM-dd}.log");
        _writerTask = Task.Run(WriteLoop);
    }

    public void Info(string message) => AddLog("INFO", message);
    public void Error(string message) => AddLog("ERROR", message);
    public void Command(string player, string command) => AddLog("CMD", $"{player}: {command}");

    private void AddLog(string level, string message)
    {
        var line = $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] [{level}] {message}";
        _queue.Add(line);
    }

    private void WriteLoop()
    {
        using var writer = new StreamWriter(_logFile, append: true) { AutoFlush = true };
        foreach (var line in _queue.GetConsumingEnumerable())
            writer.WriteLine(line);
    }

    public void Dispose()
    {
        _queue.CompleteAdding();
        _writerTask.Wait(TimeSpan.FromSeconds(3));
        _queue.Dispose();
    }
}
