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

  private static EntryQuery All(Guid id) =>
    new(id, null, null, null, HiddenFilter.All, EntrySort.Size, SortDirection.Descending, 1, 200);

  [Fact]
  public async Task FolderRankingIncludesDescendantsEmptyFoldersAndStreamsAllPages()
  {
    using var data = TemporaryDirectory.Create();
    var token = TestContext.Current.CancellationToken;
    var repo = new SqliteScanRepository(new(data.Path));
    await repo.InitializeAsync(token);
    ScanEntryDraft Folder(string path) => new(Path.GetDirectoryName(path)!, path, Path.GetFileName(path), "",
      EntryKind.Directory, FileCategory.Other, 0, DateTimeOffset.UnixEpoch, false);
    var parent = Path.Combine(Root, "one");
    var child = Path.Combine(parent, "two");
    var sibling = Path.Combine(Root, "one-more");
    var id = await SaveAsync(repo, Folder(parent), Folder(child), Folder(sibling), Folder(Path.Combine(Root, "empty")),
      FileEntry("root.txt", 9999), FileEntry("a", 5) with { ParentPath = parent, FullPath = Path.Combine(parent, "a") },
      FileEntry("b", 20, true) with { ParentPath = child, FullPath = Path.Combine(child, "b") },
      FileEntry("c", 10) with { ParentPath = sibling, FullPath = Path.Combine(sibling, "c") });
    await SaveAsync(repo, Folder(parent), FileEntry("d", 100) with { ParentPath = parent, FullPath = Path.Combine(parent, "d") });
    var query = All(id) with { RecursiveFolders = true, PageSize = 2 };
    var first = await repo.QueryEntriesAsync(query, token);
    var second = await repo.QueryEntriesAsync(query with { Page = 2 }, token);
    Assert.Equal(4, first.TotalCount);
    Assert.Equal(new long[] { 25, 20, 10, 0 }, first.Items.Concat(second.Items).Select(row => row.SizeBytes));
    Assert.Equal(parent, first.Items[0].FullPath);
    var path = Path.Combine(data.Path, "folders.csv");
    Assert.Equal(4, await CsvExporter.WriteAsync(repo, query, path, token));
    Assert.Contains("\"one\",Directory,,25,", await File.ReadAllTextAsync(path, token));
  }

  [Fact]
  public async Task AgeAndExtensionGroupsDrillIntoTheSameFiles()
  {
    using var data = TemporaryDirectory.Create();
    var token = TestContext.Current.CancellationToken;
    var repo = new SqliteScanRepository(new(data.Path));
    await repo.InitializeAsync(token);
    var day = new DateOnly(2025, 11, 1);
    int[] ages = [0, 29, 30, 89, 90, 364, 365, 1094, 1095];
    var id = await SaveAsync(repo, ages.Select((age, i) => FileEntry($"item{i}", 10) with
    {
      ModifiedAt = new DateTimeOffset(day.AddDays(-age).ToDateTime(TimeOnly.MaxValue, DateTimeKind.Local)),
      Extension = i == 0 ? "" : i % 2 == 0 ? ".txt" : ".TXT"
    }).ToArray());
    var query = All(id);
    var result = await repo.GetBreakdownAsync(query, day, token);
    Assert.Equal(new long[] { 2, 2, 2, 2, 1 }, result.Items.Select(row => row.FileCount));
    foreach (var group in result.Items)
    {
      var matches = await repo.QueryEntriesAsync(query with { Filters = group.Filters }, token);
      Assert.Equal(group.FileCount, matches.TotalCount);
      Assert.Equal(group.Bytes, matches.Items.Sum(item => item.SizeBytes));
    }
    var ext = await repo.GetBreakdownAsync(query with { PageSize = 1 }, null, token);
    Assert.Equal(2, ext.TotalPages);
    Assert.Equal(".txt", ext.Items[0].Label);
    Assert.Equal(80, ext.Items[0].Bytes);
    Assert.Equal(80d / 90, ext.Items[0].Share, 6);
    var empty = await repo.GetBreakdownAsync(query with { Page = 2, PageSize = 1 }, null, token);
    Assert.Equal("No extension", empty.Items[0].Label);
    Assert.Single((await repo.QueryEntriesAsync(query with { Filters = empty.Items[0].Filters }, token)).Items);
  }

  [Fact]
  public async Task AdvancedFiltersMatchLiteralPathsInclusiveDatesAndSizes()
  {
    using var data = TemporaryDirectory.Create();
    var token = TestContext.Current.CancellationToken;
    var repo = new SqliteScanRepository(new(data.Path));
    await repo.InitializeAsync(token);
    var target = FileEntry("file_100%.txt", 1024, true);
    var id = await SaveAsync(repo, target, FileEntry("fileX1000.txt", 1024, true),
      target with { SizeBytes = 1025 }, target with { Extension = ".pdf" },
      target with { ModifiedAt = target.ModifiedAt.AddDays(-1) }, target with { IsHidden = false });
    var day = DateOnly.FromDateTime(target.ModifiedAt.LocalDateTime);
    var editor = new Dirvexa.App.ViewModels.FilterEditor
    {
      Minimum = "1 KB", Maximum = "1024", Extension = "TXT", PathText = "_100%",
      From = day.ToString("yyyy-MM-dd"), Through = day.ToString("yyyy-MM-dd")
    };
    Assert.True(editor.TryApply(out var filters));
    var query = All(id) with { Filters = filters, Hidden = HiddenFilter.HiddenOnly, Category = FileCategory.Documents };
    var match = Assert.Single((await repo.QueryEntriesAsync(query, token)).Items);
    Assert.Equal(target.FullPath, match.FullPath);
    Assert.Equal(1, await CsvExporter.WriteAsync(repo, query, Path.Combine(data.Path, "filtered.csv"), token));
    editor.Minimum = "2 MB";
    Assert.False(editor.TryApply(out _));
    editor.Minimum = "1.5 KB";
    editor.Maximum = "2 MB";
    Assert.True(editor.TryApply(out var mb));
    Assert.Equal(1536, mb!.MinBytes);
    editor.From = "2025-02-30";
    Assert.False(editor.TryApply(out _));
    editor.Load(null);
    Assert.True(editor.TryApply(out var cleared));
    Assert.Null(cleared);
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
