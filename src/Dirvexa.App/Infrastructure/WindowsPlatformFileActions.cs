using System.Diagnostics;
using Avalonia.Controls;
using Avalonia.Platform.Storage;
using Avalonia.Input.Platform;
using Dirvexa.Core;

namespace Dirvexa.App.Infrastructure;

public sealed class WindowsPlatformFileActions(Func<Window?> getWindow) : IPlatformFileActions
{
  public async Task<string?> PickCsvPathAsync()
  {
    var window = getWindow() ?? throw new InvalidOperationException();
    var file = await window.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
    {
      Title = "Export all matching rows to a new local CSV file",
      SuggestedFileName = $"Dirvexa-{DateTime.Now:yyyyMMdd-HHmmss}.csv",
      DefaultExtension = "csv",
      FileTypeChoices = [new FilePickerFileType("CSV file") { Patterns = ["*.csv"] }]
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
