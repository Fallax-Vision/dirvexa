using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Dirvexa.Core;

namespace Dirvexa.App.ViewModels;

public sealed record DriveRow(DriveSpace Drive)
{
  public string Label => $"{Drive.Root}    {ByteFormatter.Format(Drive.Used)} used of {ByteFormatter.Format(Drive.Capacity)}";
  public string Free => $"{ByteFormatter.Format(Drive.Free)} free";
}

public sealed partial class ScanLandingViewModel(
  IScanRepository repository,
  Func<Task<string?>> pickFolder,
  Func<string, Task> startScan,
  Func<Guid, Task> openScan,
  Func<Task> showHistory,
  IPlatformFileActions fileActions) : ObservableObject
{
  public ObservableCollection<ScanListItemViewModel> RecentScans { get; } = [];

  [ObservableProperty]
  private string _pathInput = string.Empty;

  [ObservableProperty]
  private string _errorMessage = string.Empty;

  [ObservableProperty]
  private bool _isStarting;

  public bool HasRecentScans => RecentScans.Count > 0;
  public bool HasError => !string.IsNullOrWhiteSpace(ErrorMessage);

  partial void OnErrorMessageChanged(string value) => OnPropertyChanged(nameof(HasError));

  [ObservableProperty] private IReadOnlyList<DriveRow> _drives = [];
  [ObservableProperty] private string _driveButton = "Local drives";

  [RelayCommand]
  private async Task ToggleDrivesAsync()
  {
    ErrorMessage = "";
    if (Drives.Count > 0)
    {
      Drives = [];
      DriveButton = "Local drives";
      return;
    }
    DriveButton = "Checking…";
    try
    {
      Drives = (await fileActions.GetLocalDrivesAsync()).Select(d => new DriveRow(d)).ToArray();
      if (Drives.Count == 0) ErrorMessage = "No ready local drives found. Check your drives and try again.";
    }
    catch (Exception) { ErrorMessage = "Could not read disk space. Choose Local drives to retry."; }
    finally { DriveButton = Drives.Count > 0 ? "Hide drives" : "Local drives"; }
  }

  [RelayCommand]
  private void ChooseDrive(DriveRow row)
  {
    PathInput = row.Drive.Root;
    ErrorMessage = "";
  }

  private long _loadGeneration;

  internal void Forget(Guid? scanId)
  {
    ++_loadGeneration;
    if (scanId is null) RecentScans.Clear();
    else if (RecentScans.FirstOrDefault(scan => scan.Id == scanId) is { } item) RecentScans.Remove(item);
    OnPropertyChanged(nameof(HasRecentScans));
  }

  public async Task ReloadAsync()
  {
    var generation = ++_loadGeneration;
    var scans = await repository.GetRecentScansAsync(5);
    if (generation != _loadGeneration) return;
    RecentScans.Clear();
    foreach (var scan in scans) RecentScans.Add(new ScanListItemViewModel(scan));
    OnPropertyChanged(nameof(HasRecentScans));
  }

  [RelayCommand]
  private async Task BrowseAsync()
  {
    var selected = await pickFolder();
    if (!string.IsNullOrWhiteSpace(selected))
    {
      PathInput = selected;
      ErrorMessage = string.Empty;
    }
  }

  [RelayCommand]
  private async Task StartAsync()
  {
    if (IsStarting) return;
    IsStarting = true;
    ErrorMessage = string.Empty;
    try { await startScan(PathInput); }
    finally { IsStarting = false; }
  }

  [RelayCommand]
  private Task OpenRecentAsync(ScanListItemViewModel? scan) => scan is null ? Task.CompletedTask : openScan(scan.Id);

  [RelayCommand]
  private Task ViewAllAsync() => showHistory();
}
