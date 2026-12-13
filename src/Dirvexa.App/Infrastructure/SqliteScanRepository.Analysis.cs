using Dirvexa.Core;
using Microsoft.Data.Sqlite;

namespace Dirvexa.App.Infrastructure;

public sealed partial class SqliteScanRepository
{
  private static string LocalMidnight(DateOnly date) =>
    ToDatabase(new DateTimeOffset(date.ToDateTime(TimeOnly.MinValue, DateTimeKind.Local)));

  private static void RegisterSizeSum(SqliteConnection connection) =>
    connection.CreateAggregate("sum_bytes", 0L,
      (long total, long value) => SaturatingMath.AddNonNegative(total, value, out _));

  // Roll up direct file totals once per snapshot, without walking the live filesystem.
  // CROSS JOIN keeps the queue first so parent lookups use (scan_id, full_path).
  private const string FolderTotals = """
    WITH RECURSIVE volumes(snapshot, path, bytes) AS (
      SELECT scan_id, parent_path, sum_bytes(size_bytes) FROM scan_entries
      WHERE scan_id IN (@scan, @other) AND kind = @file GROUP BY scan_id, parent_path
      UNION ALL
      SELECT v.snapshot, d.parent_path, v.bytes FROM volumes v
      CROSS JOIN scan_entries d ON d.scan_id = v.snapshot AND d.full_path = v.path AND d.kind = @folderKind
      WHERE length(d.parent_path) < length(v.path)
    ), totals AS (
      SELECT snapshot, path, sum_bytes(bytes) AS bytes FROM volumes GROUP BY snapshot, path
    )
    """;

  private static void PrepareTotals(SqliteCommand command, Guid? other = null)
  {
    RegisterSizeSum(command.Connection!);
    command.Parameters.AddWithValue("@other", (object?)other?.ToString() ?? DBNull.Value);
    command.Parameters.AddWithValue("@file", (int)EntryKind.File);
  }

  private static void ConfigureFolderSizes(SqliteCommand command, EntryQuery query, string whereSql)
  {
    PrepareTotals(command);
    command.CommandText = $"""
      {FolderTotals}
      SELECT f.id, f.scan_id, f.parent_path, f.full_path, f.name, f.extension, f.kind, f.category,
        COALESCE(t.bytes, 0) AS recursive_bytes, f.modified_utc, f.is_hidden
      FROM (SELECT * FROM scan_entries WHERE {whereSql}) f
      LEFT JOIN totals t ON f.full_path = t.path
      ORDER BY recursive_bytes DESC, f.full_path, f.id
      """;
    AddEntryQueryParameters(command, query);
  }

  public Task<IReadOnlyList<MapItem>> GetMapAsync(Guid scanId, string parentPath, CancellationToken cancellationToken) =>
    Task.Run<IReadOnlyList<MapItem>>(async () =>
    {
      await using var connection = await OpenAsync(cancellationToken);
      await using var command = connection.CreateCommand();
      PrepareTotals(command);
      command.CommandText = $"""
        {FolderTotals}, children AS (
          SELECT e.name, e.full_path, e.kind,
            CASE WHEN e.kind = @file THEN e.size_bytes ELSE COALESCE(t.bytes, 0) END AS bytes
          FROM scan_entries e LEFT JOIN totals t ON e.full_path = t.path
          WHERE e.scan_id = @scan AND e.parent_path = @parent
        ), ranked AS (
          SELECT *, ROW_NUMBER() OVER (ORDER BY bytes DESC, full_path) AS position
          FROM children WHERE bytes > 0
        )
        SELECT MIN(name), MIN(full_path), MIN(kind), sum_bytes(bytes), COUNT(*)
        FROM ranked GROUP BY MIN(position, 13) ORDER BY MIN(position);
        """;
      command.Parameters.AddWithValue("@scan", scanId.ToString());
      command.Parameters.AddWithValue("@parent", parentPath);
      command.Parameters.AddWithValue("@folderKind", (int)EntryKind.Directory);
      var items = new List<MapItem>();
      await using var reader = await command.ExecuteReaderAsync(cancellationToken);
      while (await reader.ReadAsync(cancellationToken))
      {
        var count = reader.GetInt64(4);
        items.Add(count == 1
          ? new MapItem(reader.GetString(0), reader.GetString(1), (EntryKind)reader.GetInt32(2), reader.GetInt64(3))
          : new MapItem($"{count:N0} more items", parentPath, null, reader.GetInt64(3)));
      }
      return items;
    }, cancellationToken);

  public Task<ChangePage> GetFolderGrowthAsync(Guid before, Guid after, int page, CancellationToken cancellationToken) =>
    Task.Run(async () =>
    {
      const int pageSize = 50;
      await using var connection = await OpenAsync(cancellationToken);
      await using var command = connection.CreateCommand();
      PrepareTotals(command, before);
      command.CommandText = $"""
        {FolderTotals}
        SELECT d.full_path, CASE WHEN old.id IS NULL THEN NULL ELSE COALESCE(b.bytes, 0) END, a.bytes
        FROM totals a
        JOIN scan_entries d ON d.scan_id = @scan AND d.full_path = a.path AND d.kind = @folderKind
        LEFT JOIN totals b ON b.snapshot = @other AND b.path = a.path
        LEFT JOIN scan_entries old ON old.scan_id = @other AND old.full_path = d.full_path AND old.kind = @folderKind
        WHERE a.snapshot = @scan AND a.bytes > COALESCE(b.bytes, 0)
          AND EXISTS (SELECT 1 FROM scans x JOIN scans y ON x.root_path = y.root_path COLLATE NOCASE
                      WHERE x.id = @other AND y.id = @scan AND x.status <> @running AND y.status <> @running)
        ORDER BY a.bytes - COALESCE(b.bytes, 0) DESC, d.full_path, d.id
        LIMIT @limit OFFSET @offset;
        """;
      command.Parameters.AddWithValue("@scan", after.ToString());
      command.Parameters.AddWithValue("@folderKind", (int)EntryKind.Directory);
      command.Parameters.AddWithValue("@running", (int)ScanStatus.Running);
      command.Parameters.AddWithValue("@limit", pageSize + 1);
      command.Parameters.AddWithValue("@offset", (Math.Max(1, page) - 1L) * pageSize);
      var changes = new List<FileSizeChange>(pageSize);
      await using var reader = await command.ExecuteReaderAsync(cancellationToken);
      while (await reader.ReadAsync(cancellationToken))
      {
        if (changes.Count == pageSize) return new ChangePage(changes, true);
        changes.Add(new FileSizeChange(reader.GetString(0), reader.IsDBNull(1) ? null : reader.GetInt64(1), reader.GetInt64(2)));
      }
      return new ChangePage(changes, false);
    }, cancellationToken);

  // Age is measured in local calendar days at the time of the snapshot.
  private static readonly (int Days, string Label)[] AgeBands =
  [
    (0, "Under 30 days"), (30, "30–89 days"), (90, "90–364 days"),
    (365, "1–3 years"), (1095, "3 years or older")
  ];

  public Task<PagedResult<StorageGroup>> GetBreakdownAsync(
    EntryQuery query, DateOnly? ageAt, CancellationToken cancellationToken) =>
    Task.Run(async () =>
    {
      var files = query with { FolderPath = null, FilesOnly = true, RecursiveFolders = false };
      var filters = files.Filters ?? new FileFilters();
      var pageSize = Math.Clamp(query.PageSize, 1, 200);
      var page = Math.Max(1, query.Page);
      await using var connection = await OpenAsync(cancellationToken);
      RegisterSizeSum(connection);
      await using var command = connection.CreateCommand();
      var group = "lower(extension)";
      if (ageAt is DateOnly date)
      {
        var cases = new List<string>();
        for (var i = 1; i < AgeBands.Length; i++)
        {
          cases.Add($"WHEN modified_utc >= @age{i} THEN {i - 1}");
          command.Parameters.AddWithValue($"@age{i}", LocalMidnight(date.AddDays(1 - AgeBands[i].Days)));
        }
        group = $"CASE {string.Join(" ", cases)} ELSE {AgeBands.Length - 1} END";
      }
      var order = ageAt.HasValue ? "bucket" : "bytes DESC, bucket";
      command.CommandText = $"""
        SELECT {group} AS bucket, COUNT(*), sum_bytes(size_bytes) AS bytes, COUNT(*) OVER (),
               TOTAL(sum_bytes(size_bytes)) OVER ()
        FROM scan_entries WHERE {EntryFilter(files)}
        GROUP BY bucket ORDER BY {order} LIMIT @limit OFFSET @offset;
        """;
      AddEntryQueryParameters(command, files);
      command.Parameters.AddWithValue("@limit", pageSize);
      command.Parameters.AddWithValue("@offset", (page - 1L) * pageSize);
      var items = new List<StorageGroup>();
      long total = 0;
      await using var reader = await command.ExecuteReaderAsync(cancellationToken);
      while (await reader.ReadAsync(cancellationToken))
      {
        total = reader.GetInt64(3);
        string label;
        FileFilters selection;
        if (ageAt is DateOnly anchor)
        {
          var index = reader.GetInt32(0);
          label = AgeBands[index].Label;
          var from = filters.ModifiedFrom;
          var through = filters.ModifiedThrough;
          if (index + 1 < AgeBands.Length)
          {
            var start = anchor.AddDays(1 - AgeBands[index + 1].Days);
            if (from is null || from < start) from = start;
          }
          var end = anchor.AddDays(-AgeBands[index].Days);
          if (index > 0 && (through is null || through > end)) through = end;
          selection = filters with { ModifiedFrom = from, ModifiedThrough = through };
        }
        else
        {
          var ext = reader.GetString(0);
          label = ext.Length == 0 ? "No extension" : ext;
          selection = filters with { Extension = ext };
        }
        var bytes = reader.GetInt64(2);
        var allBytes = reader.GetDouble(4);
        items.Add(new StorageGroup(label, reader.GetInt64(1), bytes, selection, allBytes > 0 ? bytes / allBytes : 0));
      }
      return new PagedResult<StorageGroup>(items, total, page, pageSize);
    }, cancellationToken);
}
