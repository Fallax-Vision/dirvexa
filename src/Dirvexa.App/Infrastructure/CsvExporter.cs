using System.Globalization;
using System.Text;
using Dirvexa.Core;

namespace Dirvexa.App.Infrastructure;

public static class CsvExporter
{
  public static Task<long> WriteAsync(IScanRepository repository, EntryQuery query, string path, CancellationToken token) =>
    LocalExport.WriteAsync(path, ".csv", async stream =>
    {
      long rows = 0;
      using var writer = new StreamWriter(stream, new UTF8Encoding(true), 65536);
      writer.WriteLine("Name,Type,Category,Size (bytes),Modified (UTC),Hidden,Full path");
      await repository.VisitEntriesAsync(query, entry =>
      {
        token.ThrowIfCancellationRequested();
        var file = entry.Kind == EntryKind.File;
        var size = file || query.RecursiveFolders ? entry.SizeBytes.ToString(CultureInfo.InvariantCulture) : "";
        var category = file ? entry.Category.ToString() : "";
        writer.WriteLine($"{Quote(entry.Name)},{entry.Kind},{category},{size},{entry.ModifiedAt.UtcDateTime:O},{entry.IsHidden},{Quote(entry.FullPath)}");
        rows++;
      }, token);
      if (rows == 0) throw new InvalidOperationException("No results remain.");
      return rows;
    }, token);

  private static string Quote(string text)
  {
    // Quoting alone does not prevent spreadsheets from interpreting formulas.
    var trimmed = text.AsSpan().TrimStart();
    if ((!trimmed.IsEmpty && trimmed[0] is '=' or '+' or '-' or '@') ||
        (text.Length > 0 && text[0] is '\t' or '\r' or '\n'))
      text = "'" + text;
    return "\"" + text.Replace("\"", "\"\"") + "\"";
  }
}
