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

  private static void ConfigureFolderSizes(SqliteCommand command, EntryQuery query, string whereSql)
  {
    RegisterSizeSum(command.Connection!);
    // Propagate each direct total up the stored parent chain. Never enumerate the live filesystem.
    // CROSS JOIN keeps the work queue first so the recursive lookup uses (scan_id, full_path).
    command.CommandText = $"""
      WITH RECURSIVE volumes(path, bytes) AS (
        SELECT parent_path, sum_bytes(size_bytes) FROM scan_entries
        WHERE scan_id = @scan AND kind = @file GROUP BY parent_path
        UNION ALL
        SELECT d.parent_path, v.bytes FROM volumes v
        CROSS JOIN scan_entries d ON d.scan_id = @scan AND d.full_path = v.path AND d.kind = @folderKind
        WHERE length(d.parent_path) < length(v.path)
      ), totals AS (
        SELECT path, sum_bytes(bytes) AS bytes FROM volumes GROUP BY path
      )
      SELECT f.id, f.scan_id, f.parent_path, f.full_path, f.name, f.extension, f.kind, f.category,
        COALESCE(t.bytes, 0) AS recursive_bytes, f.modified_utc, f.is_hidden
      FROM (SELECT * FROM scan_entries WHERE {whereSql}) f
      LEFT JOIN totals t ON f.full_path = t.path
      ORDER BY recursive_bytes DESC, f.full_path, f.id
      """;
    AddEntryQueryParameters(command, query);
    command.Parameters.AddWithValue("@file", (int)EntryKind.File);
  }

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
