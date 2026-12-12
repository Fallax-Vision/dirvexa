using System.Text;

namespace Dirvexa.App.Infrastructure;

public sealed class AppLog(AppPaths paths)
{
  public const int MaximumLogBytes = 1024 * 1024;
  private readonly SemaphoreSlim _gate = new(1, 1);

  public Task WriteAsync(string message, Exception? exception = null) => Task.Run(async () =>
  {
    await _gate.WaitAsync();
    try
    {
      paths.ValidateOwnedPaths();
      var safeMessage = message.Replace('\r', ' ').Replace('\n', ' ');
      if (safeMessage.Length > 1024) safeMessage = safeMessage[..1024];
      var file = Path.Combine(paths.Logs, "dirvexa-current.log");
      var line = $"{DateTimeOffset.UtcNow:O} {safeMessage}";
      // Exception messages and stacks may contain private paths.
      if (exception is not null) line += $" [{exception.GetType().Name}; 0x{exception.HResult:X8}]";
      line += Environment.NewLine;
      if (File.Exists(file) && new FileInfo(file).Length + Encoding.UTF8.GetByteCount(line) > MaximumLogBytes)
      {
        var previous = Path.Combine(paths.Logs, "dirvexa-previous.log");
        if (File.Exists(previous)) File.Move(previous, Path.Combine(paths.Logs, "dirvexa-older.log"), true);
        File.Move(file, previous, true);
      }
      if (File.Exists(file) && (File.GetAttributes(file) & FileAttributes.ReparsePoint) != 0) return;
      await File.AppendAllTextAsync(file, line);
      TrimOldLogs();
    }
    catch
    {
      // Diagnostics must never interrupt the application.
    }
    finally
    {
      _gate.Release();
    }
  });

  private void TrimOldLogs()
  {
    foreach (var file in Directory.EnumerateFiles(paths.Logs, "dirvexa-*.log")
               .OrderByDescending(File.GetLastWriteTimeUtc)
               .Skip(3))
    {
      try { File.Delete(file); } catch { }
    }
    foreach (var file in Directory.EnumerateFiles(paths.Logs, "dirvexa-*.log"))
      if (new FileInfo(file).Length > MaximumLogBytes)
        try { File.Delete(file); } catch { }
  }
}
