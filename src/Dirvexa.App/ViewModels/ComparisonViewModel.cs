using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Dirvexa.Core;

namespace Dirvexa.App.ViewModels;

public sealed record SnapshotChoice(ScanRecord Scan)
{
  public override string ToString() =>
    $"{Scan.CompletedAt?.ToLocalTime():MMM d, yyyy · HH:mm:ss}  ·  {Scan.DisplayName}  ·  {ByteFormatter.Format(Scan.Totals.TotalBytes)}";
}

public sealed record ComparisonRow(string Label, long? Before, long? After, string? FullPath = null)
{
  public string OldSize => Before.HasValue ? ByteFormatter.Format(Before.Value) : "—";
  public string NewSize => After.HasValue ? ByteFormatter.Format(After.Value) : "—";
  public string Change => Before is null ? "Added" : After is null ? "Removed" :
    Before == After ? "Unchanged" : After > Before ? "Grew" : "Shrank";
  public long Delta => (After ?? 0) - (Before ?? 0);
  public string Difference => SignedBytes(Delta);

  public static string SignedBytes(long value) =>
    (value > 0 ? "+" : value < 0 ? "−" : "") + ByteFormatter.Format(Math.Abs(value));
}

public sealed partial class ComparisonViewModel : ObservableObject
{
  private readonly IScanRepository _repository;
  private CancellationTokenSource? _pending;
  public IReadOnlyList<SnapshotChoice> Choices { get; }

  public ComparisonViewModel(IScanRepository repository, IEnumerable<ScanListItemViewModel> scans)
  {
    _repository = repository;
    Choices = scans.Select(item => new SnapshotChoice(item.Record)).ToArray();
    _after = Choices[0];
    _before = Choices.Skip(1).FirstOrDefault(item => SameRoot(item.Scan, _after.Scan)) ?? Choices[1];
    Refresh();
  }

  [ObservableProperty] private SnapshotChoice? _before;
  [ObservableProperty] private SnapshotChoice? _after;
  [ObservableProperty] private string _summary = "";
  [ObservableProperty] private string _warning = "";
  [ObservableProperty] private string _message = "";
  [ObservableProperty] private bool _canCompareFiles;
  [ObservableProperty] private bool _showFiles;
  [ObservableProperty] private bool _isLoading;
  [ObservableProperty] private bool _hasNext;
  [ObservableProperty] private int _page = 1;
  [ObservableProperty] private IReadOnlyList<ComparisonRow> _rows = [];

  public bool HasPrevious => Page > 1;
  public bool HasWarning => Warning.Length > 0;
  public bool HasMessage => Message.Length > 0;
  partial void OnPageChanged(int value) => OnPropertyChanged(nameof(HasPrevious));
  partial void OnWarningChanged(string value) => OnPropertyChanged(nameof(HasWarning));
  partial void OnMessageChanged(string value) => OnPropertyChanged(nameof(HasMessage));
  partial void OnBeforeChanged(SnapshotChoice? value) => Refresh();
  partial void OnAfterChanged(SnapshotChoice? value) => Refresh();

  private static bool SameRoot(ScanRecord first, ScanRecord second) =>
    string.Equals(first.RootPath, second.RootPath, StringComparison.OrdinalIgnoreCase);

  internal void Cancel()
  {
    _pending?.Cancel();
    _pending = null;
    IsLoading = false;
  }

  private static string ChangeCount(long delta, string noun) =>
    $"{delta:+#,0;-#,0;0} {noun}{(Math.Abs(delta) == 1 ? "" : "s")}";

  private void Refresh()
  {
    Cancel();
    Page = 1;
    ShowFiles = HasNext = CanCompareFiles = false;
    Message = Warning = Summary = "";
    Rows = [];
    if (Before?.Scan is not { } first || After?.Scan is not { } second || first.Id == second.Id)
    {
      Warning = "Choose two different snapshots.";
      return;
    }

    var a = first.Totals;
    var b = second.Totals;
    Summary = $"{ByteFormatter.Format(a.TotalBytes)} → {ByteFormatter.Format(b.TotalBytes)}   ·   " +
      $"{ComparisonRow.SignedBytes(b.TotalBytes - a.TotalBytes)}   ·   " +
      $"{ChangeCount(b.FileCount - a.FileCount, "file")}   ·   {ChangeCount(b.FolderCount - a.FolderCount, "folder")}";
    CanCompareFiles = SameRoot(first, second);
    if (!CanCompareFiles) Warning = "Different roots. File changes require scans of the same folder.";
    if (first.Status != ScanStatus.Completed || second.Status != ScanStatus.Completed ||
        a.IssueCount > 0 || b.IssueCount > 0)
      Warning = (Warning + " Incomplete scans or skipped items can affect the differences.").Trim();

    Rows = Enum.GetValues<FileCategory>().Select(category => new ComparisonRow(
      CategoryNames.For(category),
      a.Categories.FirstOrDefault(item => item.Category == category)?.TotalBytes ?? 0,
      b.Categories.FirstOrDefault(item => item.Category == category)?.TotalBytes ?? 0))
      .OrderByDescending(row => row.Delta).ToArray();
  }

  [RelayCommand]
  private void Categories() => Refresh();

  [RelayCommand]
  private Task FilesAsync() => LoadPageAsync(1);

  [RelayCommand]
  private Task PreviousAsync() => HasPrevious ? LoadPageAsync(Page - 1) : Task.CompletedTask;

  [RelayCommand]
  private Task NextAsync() => HasNext ? LoadPageAsync(Page + 1) : Task.CompletedTask;

  private async Task LoadPageAsync(int page)
  {
    if (!CanCompareFiles || IsLoading || Before is null || After is null) return;
    using var request = new CancellationTokenSource();
    _pending = request;
    ShowFiles = IsLoading = true;
    Message = "";
    try
    {
      var result = await _repository.GetFileChangesAsync(Before.Scan.Id, After.Scan.Id, page, request.Token);
      if (request.IsCancellationRequested) return;
      Rows = result.Items.Select(item => new ComparisonRow(
        Path.GetRelativePath(After.Scan.RootPath, item.FullPath), item.Before, item.After, item.FullPath)).ToArray();
      Page = page;
      HasNext = result.HasMore;
      if (Rows.Count == 0) Message = "No added, removed, or resized files.";
    }
    catch (Exception)
    {
      if (request.IsCancellationRequested) return;
      Refresh();
      Message = "Could not compare files. Choose File changes to retry.";
    }
    finally
    {
      if (_pending == request)
      {
        IsLoading = false;
        _pending = null;
      }
    }
  }
}
