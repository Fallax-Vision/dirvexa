using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Dirvexa.Core;

namespace Dirvexa.App.ViewModels;

public sealed partial class HistoryViewModel(
  IScanRepository repository,
  Func<Guid, Task> openScan,
  Func<string, string, Task<bool>> confirm,
  Func<string, Task> rescan) : ObservableObject
{
  private long _loadGeneration;
  internal event Action<Guid?>? SnapshotsRemoved;
  public ObservableCollection<ScanListItemViewModel> Scans { get; } = [];

  [ObservableProperty]
  private bool _isLoading;

  [ObservableProperty] private string _notice = string.Empty;

  [ObservableProperty]
  [NotifyPropertyChangedFor(nameof(IsComparing))]
  private ComparisonViewModel? _comparison;

  public bool IsComparing => Comparison is not null;
  public bool CanCompare => Scans.Count > 1 && !IsLoading;
  partial void OnIsLoadingChanged(bool value) => OnPropertyChanged(nameof(CanCompare));

  [RelayCommand]
  private void Compare()
  {
    if (CanCompare) Comparison = new ComparisonViewModel(repository, Scans);
  }

  [RelayCommand]
  private void CloseComparison()
  {
    Comparison?.Cancel();
    Comparison = null;
  }

  public bool HasScans => Scans.Count > 0;

  public async Task ReloadAsync()
  {
    CloseComparison();
    var generation = ++_loadGeneration;
    IsLoading = true;
    Notice = string.Empty;
    try
    {
      var scans = await repository.GetHistoryAsync();
      if (generation != _loadGeneration) return;
      Scans.Clear();
      foreach (var scan in scans) Scans.Add(new ScanListItemViewModel(scan));
      OnPropertyChanged(nameof(HasScans));
    }
    catch (Exception)
    {
      if (generation == _loadGeneration) Notice = "History could not be loaded. Open History again to retry.";
    }
    finally
    {
      if (generation == _loadGeneration) IsLoading = false;
    }
  }

  [RelayCommand]
  private Task OpenAsync(ScanListItemViewModel? scan) => scan is null ? Task.CompletedTask : openScan(scan.Id);

  [RelayCommand]
  private Task RescanAsync(ScanListItemViewModel? scan) =>
    scan is null || IsLoading || !Scans.Contains(scan) ? Task.CompletedTask : rescan(scan.RootPath);

  [RelayCommand]
  private async Task DeleteAsync(ScanListItemViewModel? scan)
  {
    if (scan is null) return;
    if (!await confirm("Delete this scan?", $"The saved results for {scan.Name} will be removed. Files on disk are never changed.")) return;
    await DeleteHistoryAsync(scan.Id);
  }

  internal void Forget(Guid? scanId)
  {
    CloseComparison();
    ++_loadGeneration;
    if (scanId is null) Scans.Clear();
    else if (Scans.FirstOrDefault(scan => scan.Id == scanId) is { } item) Scans.Remove(item);
    OnPropertyChanged(nameof(HasScans));
    IsLoading = false;
    OnPropertyChanged(nameof(CanCompare));
  }

  private async Task DeleteHistoryAsync(Guid? scanId)
  {
    IsLoading = true;
    Notice = "Removing saved snapshots…";
    try
    {
      if (scanId is Guid id) await repository.DeleteScanAsync(id);
      else await repository.ClearHistoryAsync();
      Forget(scanId);
      SnapshotsRemoved?.Invoke(scanId);
      Notice = "History updated.";
    }
    catch (Exception) { Notice = "History could not be updated. Try again."; }
    finally { IsLoading = false; }
  }

  [RelayCommand]
  private async Task ClearAsync()
  {
    if (!HasScans) return;
    if (!await confirm("Clear scan history?", "All saved scan snapshots will be removed. Files on disk are never changed.")) return;
    await DeleteHistoryAsync(null);
  }
}
