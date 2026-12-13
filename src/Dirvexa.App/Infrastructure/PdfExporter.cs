using Dirvexa.App.ViewModels;
using Dirvexa.Core;
using SkiaSharp;

namespace Dirvexa.App.Infrastructure;

public static class PdfExporter
{
  public static Task WriteAsync(IScanRepository repository, Guid id, string path, CancellationToken token) =>
    LocalExport.WriteAsync(path, ".pdf", async stream =>
    {
      var scan = await repository.GetScanAsync(id, token) ?? throw new InvalidOperationException();
      var query = new EntryQuery(id, null, null, null, HiddenFilter.All, EntrySort.Size, SortDirection.Descending, 1, 5);
      var folders = await repository.QueryEntriesAsync(query with { RecursiveFolders = true }, token);
      var files = await repository.QueryEntriesAsync(query with { FilesOnly = true }, token);
      token.ThrowIfCancellationRequested();
      if (await repository.GetScanAsync(id, token) is null) throw new InvalidOperationException();
      // Keep filesystem write errors out of the native PDF callbacks.
      using var pdf = new MemoryStream();
      Render(pdf, scan, folders.Items, files.Items);
      pdf.Position = 0;
      await pdf.CopyToAsync(stream, token);
      return true;
    }, token);

  private static void Render(Stream stream, ScanRecord scan, IReadOnlyList<ScanEntryRecord> folders,
    IReadOnlyList<ScanEntryRecord> files)
  {
    using var document = SKDocument.CreatePdf(stream);
    var canvas = document.BeginPage(595, 842);
    using var regular = SKTypeface.FromFamilyName("Segoe UI");
    using var bold = SKTypeface.FromFamilyName("Segoe UI", SKFontStyle.Bold);
    using var paint = new SKPaint { IsAntialias = true };
    var ink = new SKColor(25, 42, 36);
    var accent = new SKColor(4, 114, 54);
    var pale = new SKColor(231, 243, 235);
    var muted = new SKColor(73, 93, 83);

    void Text(string value, float x, float y, float size = 11, bool strong = false,
      SKColor? color = null, float width = 515, bool right = false)
    {
      using var font = new SKFont(strong ? bold : regular, size);
      paint.Color = color ?? ink;
      if (font.MeasureText(value) > width)
      {
        var tail = value.AsSpan(Math.Max(0, value.Length - 128));
        while (!tail.IsEmpty && (char.IsLowSurrogate(tail[0]) || font.MeasureText(tail) > width - 65)) tail = tail[1..];
        var prefix = value.AsSpan(0, Math.Min(6, value.Length));
        if (char.IsHighSurrogate(prefix[^1])) prefix = prefix[..^1];
        value = $"{prefix}…{tail}";
      }
      canvas.DrawText(value, x, y, right ? SKTextAlign.Right : SKTextAlign.Left, font, paint);
    }

    void Box(float x, float y, float width, float height, SKColor color)
    {
      paint.Color = color;
      canvas.DrawRect(x, y, width, height, paint);
    }

    var totals = scan.Totals;
    Text("Dirvexa", 40, 53, 21, true, accent);
    Text("STORAGE REPORT", 555, 51, 11, true, muted, right: true);
    Box(40, 65, 515, 2, accent);
    Text(scan.RootPath, 40, 92, 13, true);
    Text($"{(scan.CompletedAt ?? scan.StartedAt).ToLocalTime():MMM d, yyyy · HH:mm:ss}   /   Full snapshot", 40, 112, color: muted);
    var incomplete = scan.Status != ScanStatus.Completed || totals.IssueCount > 0;
    if (incomplete)
      Text($"Incomplete scan · {totals.IssueCount:N0} issues · Sizes may be understated.", 40, 132, color: new SKColor(150, 70, 0));

    Box(40, 148, 515, 64, pale);
    void Metric(string label, string value, float x)
    {
      Text(label, x, 169, 10, true, muted);
      Text(value, x, 195, 15, true);
    }
    Metric("TOTAL SIZE", ByteFormatter.Format(totals.TotalBytes), 54);
    Metric("FILES", totals.FileCount.ToString("N0"), 230);
    Metric("FOLDERS", totals.FolderCount.ToString("N0"), 401);

    Text("Storage by category", 40, 245, 14, true);
    var y = 270;
    foreach (var category in Enum.GetValues<FileCategory>()
      .Select(c => totals.Categories.FirstOrDefault(t => t.Category == c) ?? new(c, 0, 0))
      .OrderByDescending(c => c.TotalBytes))
    {
      var share = totals.TotalBytes == 0 ? 0 : Math.Clamp((double)category.TotalBytes / totals.TotalBytes, 0, 1);
      Text(CategoryNames.For(category.Category), 40, y);
      Box(165, y - 8, 217, 8, pale);
      Box(165, y - 8, (float)(217 * share), 8, accent);
      Text(share.ToString("P1"), 445, y, color: muted, right: true);
      Text(ByteFormatter.Format(category.TotalBytes), 555, y, strong: true, right: true);
      y += 21;
    }

    void Ranking(string title, IReadOnlyList<ScanEntryRecord> entries, int top)
    {
      Text(title, 40, top, 14, true);
      Box(40, top + 9, 515, 1, pale);
      if (entries.Count == 0) Text("None recorded", 40, top + 30, color: muted);
      foreach (var entry in entries)
      {
        top += 24;
        Text(Path.GetRelativePath(scan.RootPath, entry.FullPath), 40, top + 5, width: 400);
        Text(ByteFormatter.Format(entry.SizeBytes), 555, top + 5, strong: true, right: true);
      }
    }
    Ranking("Largest folders including subfolders", folders, 440);
    Ranking("Largest files", files, 605);
    Box(40, 777, 515, 1, accent);
    Text("Paths are relative to the scan root. Folder sizes overlap. Long paths may be shortened.", 40, 797, 10, color: muted);
    Text("1 / 1", 555, 797, 10, true, right: true);
    document.EndPage();
    document.Close();
  }
}
