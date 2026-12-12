using Dirvexa.App.Infrastructure;
using Dirvexa.Core;

namespace Dirvexa.Tests;

public sealed class StorageTests
{
  [Fact]
  public async Task LogsRotateWithinBudgetAndOmitExceptionPaths()
  {
    using var data = TemporaryDirectory.Create();
    var paths = new AppPaths(data.Path);
    for (var i = 0; i < 7; i++)
      await File.WriteAllTextAsync(Path.Combine(paths.Logs, $"dirvexa-2026010{i}.log"), new string('x', AppLog.MaximumLogBytes + 1));
    var log = new AppLog(paths);
    await log.WriteAsync("Test operation failed.", new IOException(@"Private C:\sensitive\filename.txt"));
    for (var i = 0; i < 3100; i++) await log.WriteAsync(new string('x', 1024));
    await log.WriteAsync("Recent failure.", new IOException(@"Private C:\sensitive\filename.txt"));
    var files = Directory.GetFiles(paths.Logs, "dirvexa-*.log");
    Assert.InRange(files.Length, 1, 3);
    Assert.All(files, file => Assert.InRange(new FileInfo(file).Length, 1, AppLog.MaximumLogBytes));
    var current = await File.ReadAllTextAsync(Path.Combine(paths.Logs, "dirvexa-current.log"));
    Assert.Contains("IOException", current);
    Assert.DoesNotContain("sensitive", current);
  }

  [Fact]
  public async Task InterruptedScansRecoverAsVisiblePartialSnapshots()
  {
    using var data = TemporaryDirectory.Create();
    var repository = new SqliteScanRepository(new(data.Path));
    await repository.InitializeAsync();
    var id = await repository.CreateScanAsync(@"C:\Test", "Interrupted", DateTimeOffset.UtcNow, default);
    await repository.AppendBatchAsync(id, [new(@"C:\Test", @"C:\Test\notes.txt", "notes.txt", ".txt", EntryKind.File, FileCategory.Documents, 512, DateTimeOffset.UtcNow, true)], [], default);
    await repository.RecoverInterruptedScansAsync();
    var record = Assert.Single(await repository.GetHistoryAsync());
    Assert.Equal(ScanStatus.CanceledPartial, record.Status);
    Assert.Equal(512, record.Totals.TotalBytes);
    Assert.Equal(1, record.Totals.HiddenFileCount);
    Assert.Equal(512, Assert.Single(record.Totals.Categories, item => item.Category == FileCategory.Documents).TotalBytes);
    await repository.RecoverInterruptedScansAsync();
    Assert.Single(await repository.GetHistoryAsync());
  }

  [Fact]
  public async Task ClearingHistoryPreservesActiveScanAndCanReclaimAfterCompletion()
  {
    using var data = TemporaryDirectory.Create();
    var repository = new SqliteScanRepository(new(data.Path));
    await repository.InitializeAsync();
    var active = await repository.CreateScanAsync(@"C:\Test", "Active", DateTimeOffset.UtcNow, default);
    await repository.ClearHistoryAsync();
    Assert.NotNull(await repository.GetScanAsync(active));
    await repository.FinalizeScanAsync(active, ScanStatus.Completed, new(0, 0, 0, 0, 0, 0, []), DateTimeOffset.UtcNow, default);
    await repository.DeleteScanAsync(active);
    Assert.Null(await repository.GetScanAsync(active));
  }
}
