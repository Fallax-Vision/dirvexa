using Dirvexa.App.Infrastructure;
using Dirvexa.Core;

namespace Dirvexa.Tests;

public sealed class AnalysisTests
{
  private const string Root = @"C:\Example";
  private static ScanEntryDraft FileEntry(string name, long bytes, bool hidden = false) =>
    new(Root, Path.Combine(Root, name), name, ".txt", EntryKind.File, FileCategory.Documents,
      bytes, DateTimeOffset.UnixEpoch, hidden);

  private static async Task<Guid> SaveAsync(SqliteScanRepository repo, params ScanEntryDraft[] entries)
  {
    var id = await repo.CreateScanAsync(Root, "Example", DateTimeOffset.UtcNow, TestContext.Current.CancellationToken);
    await repo.AppendBatchAsync(id, entries, [], TestContext.Current.CancellationToken);
    await repo.FinalizeScanAsync(id, ScanStatus.Completed,
      new(entries.Sum(e => e.SizeBytes), entries.Length, 0, 0, 0, 0, []), DateTimeOffset.UtcNow, TestContext.Current.CancellationToken);
    return id;
  }

  [Fact]
  public async Task FileComparisonShowsAdditionsRemovalsAndSizeChangesAcrossPages()
  {
    using var data = TemporaryDirectory.Create();
    var repo = new SqliteScanRepository(new(data.Path));
    await repo.InitializeAsync(TestContext.Current.CancellationToken);
    var before = await SaveAsync(repo, FileEntry("unchanged", 10), FileEntry("gone", 500),
      FileEntry("up", 2), FileEntry("down", 120), FileEntry("empty", 0));
    var after = await SaveAsync(repo, [FileEntry("unchanged", 10), FileEntry("up", 302),
      FileEntry("down", 20), .. Enumerable.Range(1, 52).Select(i => FileEntry($"new{i}", 12))]);
    var first = await repo.GetFileChangesAsync(before, after, 1, TestContext.Current.CancellationToken);
    var second = await repo.GetFileChangesAsync(before, after, 2, TestContext.Current.CancellationToken);
    Assert.True(first.HasMore);
    Assert.False(second.HasMore);
    var all = first.Items.Concat(second.Items).ToList();
    Assert.Equal(56, all.Select(x => x.FullPath).Distinct().Count());
    Assert.Equal(56, all.Count);
    Assert.Null(all[0].After);
    Assert.Equal(-500, all[0].Delta);
    Assert.Equal(300, all[1].Delta);
    Assert.Equal(-100, all[2].Delta);
    Assert.Null(all[3].Before);
    Assert.Equal(0, all[^1].Delta);
    Assert.DoesNotContain(all, x => x.FullPath.EndsWith("unchanged"));
    await repo.DeleteScanAsync(before, TestContext.Current.CancellationToken);
    Assert.Empty((await repo.GetFileChangesAsync(before, after, 1, TestContext.Current.CancellationToken)).Items);
  }

  [Fact]
  public async Task CsvStreamsAllFilteredPagesWithSafeSpreadsheetFields()
  {
    using var data = TemporaryDirectory.Create();
    var repo = new SqliteScanRepository(new(data.Path));
    await repo.InitializeAsync(TestContext.Current.CancellationToken);
    var id = await SaveAsync(repo, [FileEntry(" @formula,100%.txt", 701, true),
      FileEntry("=1+2,100%.txt", 702, true), FileEntry("other.txt", 800, true),
      FileEntry("visible100%.txt", 999), FileEntry("100x.txt", 903, true),
      .. Enumerable.Range(1, 600).Select(i => FileEntry($"100%-{i}.txt", i, true))]);
    var query = new EntryQuery(id, null, "100%", FileCategory.Documents, HiddenFilter.HiddenOnly,
      EntrySort.Size, SortDirection.Descending, 3, 200, FilesOnly: true);
    var path = Path.Combine(data.Path, "results.csv");
    Assert.Equal(602, await CsvExporter.WriteAsync(repo, query, path, TestContext.Current.CancellationToken));
    var rows = await File.ReadAllLinesAsync(path, TestContext.Current.CancellationToken);
    Assert.Equal(603, rows.Length);
    Assert.StartsWith("\"'=1+2,100%.txt\",File,Documents,702,", rows[1]);
    Assert.StartsWith("\"' @formula,100%.txt\"", rows[2]);
    Assert.StartsWith("\"100%-1.txt\"", rows[^1]);
    Assert.Contains("1970-01-01T00:00:00.0000000Z", rows[1]);
  }

  [Fact]
  public async Task ExportRejectsUnsafeOrExistingTargetsAndLeavesNoPartialFile()
  {
    using var data = TemporaryDirectory.Create();
    var repo = new SqliteScanRepository(new(data.Path));
    await repo.InitializeAsync(TestContext.Current.CancellationToken);
    var query = new EntryQuery(Guid.NewGuid(), Root, null, null, HiddenFilter.All,
      EntrySort.Name, SortDirection.Ascending, 1, 200);
    var path = Path.Combine(data.Path, "existing.csv");
    await File.WriteAllTextAsync(path, "original", TestContext.Current.CancellationToken);
    foreach (var target in new[] { path, Path.Combine(data.Path, "new.exe"), @"\\server\share\new.csv" })
      await Assert.ThrowsAsync<ArgumentException>(() => CsvExporter.WriteAsync(repo, query, target, TestContext.Current.CancellationToken));
    Assert.Equal("original", await File.ReadAllTextAsync(path, TestContext.Current.CancellationToken));
    var empty = Path.Combine(data.Path, "empty.csv");
    await Assert.ThrowsAsync<InvalidOperationException>(() => CsvExporter.WriteAsync(repo, query, empty, TestContext.Current.CancellationToken));
    await Assert.ThrowsAnyAsync<OperationCanceledException>(() => CsvExporter.WriteAsync(repo, query, empty, new CancellationToken(true)));
    Assert.False(File.Exists(empty));
    Assert.Empty(Directory.EnumerateFiles(data.Path, "*.tmp"));
  }
}
