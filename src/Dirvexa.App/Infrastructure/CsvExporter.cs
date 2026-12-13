using System.Globalization;
using System.Text;
using Dirvexa.Core;

namespace Dirvexa.App.Infrastructure;

public static class CsvExporter
{
  public static Task<long> WriteAsync(IScanRepository repository, EntryQuery query, string path, CancellationToken token) =>
    Task.Run(async () =>
    {
      var directory = Path.GetDirectoryName(path);
      if (directory is null || !Path.IsPathFullyQualified(path) ||
          !string.Equals(Path.GetExtension(path), ".csv", StringComparison.OrdinalIgnoreCase) ||
          Path.GetFileName(path).IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 ||
          !string.Equals(PathValidator.ValidateLocalDirectory(directory).NormalizedPath,
            Path.TrimEndingDirectorySeparator(directory), StringComparison.OrdinalIgnoreCase))
        throw new ArgumentException("Choose a local folder and a .csv filename.");

      if (File.Exists(path)) throw new ArgumentException("Choose a new filename. Existing files are never replaced.");
      var temporary = Path.Combine(directory, $".dirvexa-{Guid.NewGuid():N}.tmp");
      long rows = 0;
      var created = false;
      try
      {
        using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
        {
          created = true;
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
        }
        token.ThrowIfCancellationRequested();
        if (rows == 0) throw new InvalidOperationException("No results remain.");
        File.Move(temporary, path);
        created = false;
        return rows;
      }
      finally
      {
        if (created) File.Delete(temporary);
      }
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
