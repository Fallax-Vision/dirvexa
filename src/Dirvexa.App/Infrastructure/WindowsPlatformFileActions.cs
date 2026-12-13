using System.Diagnostics;
using Avalonia.Controls;
using Avalonia.Platform.Storage;
using Avalonia.Input.Platform;
using Dirvexa.Core;

namespace Dirvexa.App.Infrastructure;

public sealed class WindowsPlatformFileActions(Func<Window?> getWindow) : IPlatformFileActions
{
  public Task<IReadOnlyList<DriveSpace>> GetLocalDrivesAsync() =>
    Task.Run<IReadOnlyList<DriveSpace>>(() =>
    {
      var drives = new List<DriveSpace>();
      foreach (var drive in DriveInfo.GetDrives())
      {
        try
        {
          if (drive.DriveType is not (DriveType.Fixed or DriveType.Removable or DriveType.Ram) || !drive.IsReady) continue;
          var capacity = drive.TotalSize;
          if (capacity > 0) drives.Add(new(drive.Name, capacity, Math.Clamp(drive.TotalFreeSpace, 0, capacity)));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
          // Removable media may disappear between enumeration and the space query.
        }
      }
      return drives;
    });

  public Task<string?> PickCsvPathAsync() => PickExportPathAsync("csv", "Export all matching rows to a new local CSV file");
  public Task<string?> PickPdfPathAsync() => PickExportPathAsync("pdf", "Save full snapshot report as a new local PDF");

  private async Task<string?> PickExportPathAsync(string extension, string title)
  {
    var window = getWindow() ?? throw new InvalidOperationException();
    var file = await window.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
    {
      Title = title,
      SuggestedFileName = $"Dirvexa-{DateTime.Now:yyyyMMdd-HHmmss}.{extension}",
      DefaultExtension = extension,
      FileTypeChoices = [new FilePickerFileType($"{extension.ToUpperInvariant()} file") { Patterns = [$"*.{extension}"] }]
    });
    if (file is null) return null;
    using (file) return file.TryGetLocalPath() ?? throw new IOException();
  }

  public Task OpenAsync(string path) => Task.Run(() =>
  {
    EnsureExists(path);
    Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
  });

  public Task RevealAsync(string path) => Task.Run(() =>
  {
    EnsureExists(path);
    var startInfo = new ProcessStartInfo(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe")) { UseShellExecute = false };
    startInfo.ArgumentList.Add($"/select,{path}");
    Process.Start(startInfo);
  });

  public async Task CopyPathAsync(string path)
  {
    var clipboard = getWindow()?.Clipboard;
    if (clipboard is null) throw new InvalidOperationException("The clipboard is unavailable.");
    await clipboard.SetTextAsync(path);
  }

  public Task OpenUriAsync(Uri uri) => Task.Run(() =>
  {
    if (!OfficialReleaseUriValidator.IsTrustedReleasePage(uri))
      throw new InvalidOperationException("Only official Dirvexa release links can be opened.");
    Process.Start(new ProcessStartInfo(uri.AbsoluteUri) { UseShellExecute = true });
  });

  private static void EnsureExists(string path)
  {
    if (!File.Exists(path) && !Directory.Exists(path))
      throw new FileNotFoundException("This item has moved or no longer exists.", path);
  }
}
