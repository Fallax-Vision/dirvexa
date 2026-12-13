using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Dirvexa.Core;
using Dirvexa.App.Infrastructure;

namespace Dirvexa.App.ViewModels;

public sealed partial class ResultsViewModel(
  IScanRepository repository,
  IPlatformFileActions fileActions,
  Func<Task> newScan,
  Func<string, Task> rescan) : ObservableObject
{
  private const int PageSize = 200;
  private Guid _scanId;
  private EntryQuery? _displayedQuery;
  private long _requestGeneration;
  private bool _resettingFilters;
  private CancellationTokenSource? _queryCancellation;
  private EntrySort _sort = EntrySort.Size;
  private SortDirection _sortDirection = SortDirection.Descending;

  public ObservableCollection<SummaryMetricViewModel> Metrics { get; } = [];
  public ObservableCollection<EntryItemViewModel> Entries { get; } = [];
  public ObservableCollection<FolderNodeViewModel> FolderRoots { get; } = [];
  public ObservableCollection<string> Issues { get; } = [];
  public ObservableCollection<CategoryFilterViewModel> CategoryFilters { get; } =
  [
    new("All categories", null),
    .. Enum.GetValues<FileCategory>().Select(category => new CategoryFilterViewModel(CategoryNames.For(category), category))
  ];
  public ObservableCollection<HiddenFilterViewModel> HiddenFilters { get; } =
  [
    new("All items", HiddenFilter.All),
    new("Hidden only", HiddenFilter.HiddenOnly),
    new("Visible only", HiddenFilter.VisibleOnly)
  ];

  [ObservableProperty] private string _title = "Results";
  [ObservableProperty] private string _rootPath = string.Empty;
  [ObservableProperty] private string _statusLabel = string.Empty;
  [ObservableProperty] private string _searchText = string.Empty;
  [ObservableProperty] private string _selectedFolderPath = string.Empty;
  [ObservableProperty] private CategoryFilterViewModel? _selectedCategoryFilter;
  [ObservableProperty] private HiddenFilterViewModel? _selectedHiddenFilter;
  [ObservableProperty] private EntryItemViewModel? _selectedEntry;
  [ObservableProperty] private int _currentPage = 1;
  [ObservableProperty] private int _totalPages = 1;
  [ObservableProperty] private string _resultCount = "0 items";
  [ObservableProperty] private string _notice = string.Empty;
  [ObservableProperty] private bool _isLoading;
  [ObservableProperty] private bool _areIssuesVisible;
  [ObservableProperty] private bool _isTreeVisible = true;

  [ObservableProperty]
  [NotifyPropertyChangedFor(nameof(CanExport))]
  private bool _isExporting;

  public bool CanExport => !IsLoading && !IsExporting && (HasEntries || Groups.Count > 0) && _displayedQuery is not null;
  public bool HasIssues => Issues.Count > 0;
  public bool HasNotice => !string.IsNullOrWhiteSpace(Notice);
  public bool CanGoBack => !IsLoading && CurrentPage > 1;
  public bool CanGoForward => !IsLoading && CurrentPage < TotalPages;
  public bool HasSelectedEntry => SelectedEntry is not null;
  public bool HasEntries => Entries.Count > 0;
  public bool IsEmpty => !IsLoading && !HasEntries && Groups.Count == 0;

  partial void OnIsTreeVisibleChanged(bool value) => OnPropertyChanged(nameof(ShowFolderTree));
  partial void OnSelectedFolderPathChanged(string value) => UpdateBreadcrumbs();

  partial void OnIsLoadingChanged(bool value)
  {
    OnPropertyChanged(nameof(CanExport));
    OnPropertyChanged(nameof(IsEmpty));
    OnPropertyChanged(nameof(CanGoBack));
    OnPropertyChanged(nameof(CanGoForward));
  }

  partial void OnSelectedCategoryFilterChanged(CategoryFilterViewModel? value) { if (!_resettingFilters) _ = ApplyFiltersAsync(); }
  partial void OnSelectedHiddenFilterChanged(HiddenFilterViewModel? value) { if (!_resettingFilters) _ = ApplyFiltersAsync(); }

  partial void OnNoticeChanged(string value) => OnPropertyChanged(nameof(HasNotice));
  partial void OnSelectedEntryChanged(EntryItemViewModel? value)
  {
    OnPropertyChanged(nameof(HasSelectedEntry));
    OnPropertyChanged(nameof(CanBrowseEntry));
  }

  internal Guid ScanId => _scanId;

  internal void Reset()
  {
    ExportCsvCommand.Cancel();
    _displayedQuery = null;
    SetMode(ResultMode.Browse);
    SetFilters(null);
    SelectedNode = null;
    EditingFilters = false;
    _queryCancellation?.Cancel();
    _queryCancellation = null;
    _requestGeneration++;
    _scanId = Guid.Empty;
    IsLoading = false;
    SelectedEntry = null;
    SearchText = string.Empty;
    SelectedFolderPath = RootPath = StatusLabel = Notice = string.Empty;
    Title = "Results";
    AreIssuesVisible = false;
    FolderRoots.Clear();
    Metrics.Clear();
    Issues.Clear();
    OnPropertyChanged(nameof(HasIssues));
    ClearEntries();
  }

  private void ClearEntries()
  {
    Entries.Clear();
    Groups = [];
    CurrentPage = TotalPages = 1;
    ResultCount = "0 items";
    OnPropertyChanged(nameof(HasEntries));
    OnPropertyChanged(nameof(IsEmpty));
    OnPropertyChanged(nameof(CanGoBack));
    OnPropertyChanged(nameof(CanGoForward));
  }

  public async Task LoadAsync(Guid scanId)
  {
    Reset();
    var generation = _requestGeneration;
    IsLoading = true;
    _scanId = scanId;
    ScanRecord? scan;
    IReadOnlyList<ScanIssueRecord> issues;
    try
    {
      scan = await repository.GetScanAsync(scanId);
      if (generation != _requestGeneration) return;
      if (scan is null) throw new InvalidOperationException("The scan could not be found.");
      issues = await repository.GetIssuesAsync(scanId, 100);
      if (generation != _requestGeneration) return;
    }
    catch
    {
      if (generation != _requestGeneration) return;
      Reset();
      throw;
    }
    _snapshotDate = DateOnly.FromDateTime((scan.CompletedAt ?? scan.StartedAt).LocalDateTime);
    Title = scan.DisplayName;
    RootPath = scan.RootPath;
    SelectedFolderPath = scan.RootPath;
    StatusLabel = scan.Status switch
    {
      ScanStatus.CanceledPartial => "Canceled / Partial",
      ScanStatus.Failed => "Completed with errors",
      _ => "Completed"
    };

    BuildMetrics(scan);
    foreach (var issue in issues)
      Issues.Add($"{issue.Path} · {issue.Message}");
    OnPropertyChanged(nameof(HasIssues));

    var rootNode = new FolderNodeViewModel(scan.RootPath, scan.DisplayName, scan.Totals.FolderCount > 0, LoadChildrenAsync)
    {
      IsExpanded = true
    };
    FolderRoots.Add(rootNode);
    _resettingFilters = true;
    SelectedCategoryFilter = CategoryFilters[0];
    SelectedHiddenFilter = HiddenFilters[0];
    _resettingFilters = false;
    CurrentPage = 1;
    await LoadEntriesAsync();
  }

  public async Task SelectFolderAsync(FolderNodeViewModel? folder)
  {
    if (!IsBrowsing || folder is null || string.IsNullOrWhiteSpace(folder.FullPath)) return;
    await BrowseAsync(folder.FullPath);
  }

  public async Task SortAsync(EntrySort sort)
  {
    if (!IsBrowsing) return;
    if (_sort == sort)
      _sortDirection = _sortDirection == SortDirection.Ascending ? SortDirection.Descending : SortDirection.Ascending;
    else
    {
      _sort = sort;
      _sortDirection = sort is EntrySort.Name or EntrySort.Path or EntrySort.Category
        ? SortDirection.Ascending
        : SortDirection.Descending;
    }
    CurrentPage = 1;
    await LoadEntriesAsync();
  }

  [RelayCommand]
  private async Task ToggleLargestAsync()
  {
    SetMode(LargestFiles ? ResultMode.Browse : ResultMode.LargestFiles);
    await ApplyFiltersAsync();
  }

  [RelayCommand(IncludeCancelCommand = true)]
  private async Task ExportCsvAsync(CancellationToken token)
  {
    if (!CanExport || _displayedQuery is not { } query) return;
    IsExporting = true;
    Notice = string.Empty;
    try
    {
      var path = await fileActions.PickCsvPathAsync();
      if (path is null || token.IsCancellationRequested) return;
      Notice = "Exporting all matching rows…";
      var rows = await CsvExporter.WriteAsync(repository, query, path, token);
      if (_scanId == query.ScanId) Notice = $"Exported {rows:N0} rows to CSV.";
    }
    catch (OperationCanceledException) when (token.IsCancellationRequested)
    {
      if (_scanId == query.ScanId) Notice = "Export canceled.";
    }
    catch (Exception error)
    {
      if (_scanId == query.ScanId)
        Notice = error is ArgumentException ? "Choose a new .csv filename in a local folder." :
          "Export failed. Check the folder and free space, then retry.";
    }
    finally { IsExporting = false; }
  }

  [RelayCommand]
  private async Task ApplyFiltersAsync()
  {
    CurrentPage = 1;
    await LoadEntriesAsync();
  }

  [RelayCommand]
  private async Task ClearSearchAsync()
  {
    SearchText = string.Empty;
    SetFilters(null);
    _resettingFilters = true;
    SelectedCategoryFilter = CategoryFilters[0];
    SelectedHiddenFilter = HiddenFilters[0];
    _resettingFilters = false;
    CurrentPage = 1;
    await LoadEntriesAsync();
  }

  [RelayCommand]
  private async Task PreviousPageAsync()
  {
    if (!CanGoBack) return;
    CurrentPage--;
    await LoadEntriesAsync();
  }

  [RelayCommand]
  private async Task NextPageAsync()
  {
    if (!CanGoForward) return;
    CurrentPage++;
    await LoadEntriesAsync();
  }

  [RelayCommand]
  private Task RescanAsync() => rescan(RootPath);

  [RelayCommand]
  private Task NewScanAsync() => newScan();

  [RelayCommand]
  private async Task OpenEntryAsync() => await RunFileActionAsync(path => fileActions.OpenAsync(path));

  [RelayCommand]
  private async Task RevealEntryAsync() => await RunFileActionAsync(path => fileActions.RevealAsync(path));

  [RelayCommand]
  private async Task CopyPathAsync()
  {
    if (await RunFileActionAsync(path => fileActions.CopyPathAsync(path)))
      Notice = "Path copied to the clipboard.";
  }

  [RelayCommand]
  private void ToggleIssues() => AreIssuesVisible = !AreIssuesVisible;

  [RelayCommand]
  private void ToggleTree() => IsTreeVisible = !IsTreeVisible;

  private async Task LoadEntriesAsync()
  {
    if (_scanId == Guid.Empty || RootPath.Length == 0) return;
    var generation = ++_requestGeneration;
    _queryCancellation?.Cancel();
    using var cancellation = new CancellationTokenSource();
    _queryCancellation = cancellation;
    IsLoading = true;
    SelectedEntry = null;
    Notice = string.Empty;
    try
    {
      var query = new EntryQuery(
        _scanId,
        IsBrowsing && _filters is null ? SelectedFolderPath : null,
        SearchText,
        LargestFolders ? null : SelectedCategoryFilter?.Value,
        SelectedHiddenFilter?.Value ?? HiddenFilter.All,
        IsBrowsing ? _sort : EntrySort.Size,
        IsBrowsing ? _sortDirection : SortDirection.Descending,
        CurrentPage,
        PageSize,
        FilesOnly: LargestFiles || IsBreakdown,
        RecursiveFolders: LargestFolders,
        Filters: LargestFolders ? null : _filters);
      if (IsBreakdown)
      {
        var ageAt = SelectedView.Mode == ResultMode.FileAge ? _snapshotDate : (DateOnly?)null;
        var result = await repository.GetBreakdownAsync(query, ageAt, cancellation.Token);
        if (generation != _requestGeneration) return;
        Entries.Clear();
        Groups = result.Items.Select(group => new StorageRow(group)).ToArray();
        TotalPages = result.TotalPages;
        ResultCount = $"{result.TotalCount:N0} {(result.TotalCount == 1 ? "group" : "groups")}";
      }
      else
      {
        var result = await repository.QueryEntriesAsync(query, cancellation.Token);
        if (generation != _requestGeneration) return;
        Groups = [];
        Entries.Clear();
        foreach (var item in result.Items) Entries.Add(new EntryItemViewModel(item, LargestFolders));
        TotalPages = result.TotalPages;
        ResultCount = $"{result.TotalCount:N0} {(result.TotalCount == 1 ? "item" : "items")}";
      }
      _displayedQuery = query;
      OnPropertyChanged(nameof(ShowBreadcrumbs));
      OnPropertyChanged(nameof(HasEntries));
      OnPropertyChanged(nameof(IsEmpty));
      OnPropertyChanged(nameof(CanGoBack));
      OnPropertyChanged(nameof(CanGoForward));
    }
    catch (OperationCanceledException) when (cancellation.IsCancellationRequested) { }
    catch (Exception)
    {
      if (generation != _requestGeneration) return;
      _displayedQuery = null;
      ClearEntries();
      Notice = "Results could not be loaded. Try searching again.";
    }
    finally
    {
      if (generation == _requestGeneration)
      {
        _queryCancellation = null;
        IsLoading = false;
      }
    }
  }

  private async Task LoadChildrenAsync(FolderNodeViewModel node)
  {
    var scanId = _scanId;
    var page = await repository.GetChildFoldersAsync(scanId, node.FullPath);
    if (scanId != _scanId) return;
    node.Children.Clear();
    foreach (var child in page.Items)
      node.Children.Add(new FolderNodeViewModel(child.FullPath, child.Name, child.HasChildren, LoadChildrenAsync));
    if (page.IsTruncated)
      Notice = "This folder has more than 2,000 direct subfolders. Use scan-wide search to inspect the remaining items.";
  }

  private void BuildMetrics(ScanRecord scan)
  {
    Metrics.Clear();
    Metrics.Add(new SummaryMetricViewModel("Folder size", ByteFormatter.Format(scan.Totals.TotalBytes), "Logical size"));
    Metrics.Add(new SummaryMetricViewModel("All folders", scan.Totals.FolderCount.ToString("N0")));
    Metrics.Add(new SummaryMetricViewModel("Hidden folders", scan.Totals.HiddenFolderCount.ToString("N0")));
    Metrics.Add(new SummaryMetricViewModel("All files", scan.Totals.FileCount.ToString("N0")));
    Metrics.Add(new SummaryMetricViewModel("Hidden files", scan.Totals.HiddenFileCount.ToString("N0")));
    var totals = scan.Totals.Categories.ToDictionary(total => total.Category);
    foreach (var category in Enum.GetValues<FileCategory>())
    {
      var total = totals.GetValueOrDefault(category, new CategoryTotal(category, 0, 0));
      Metrics.Add(new SummaryMetricViewModel(CategoryNames.For(category), total.FileCount.ToString("N0"), ByteFormatter.Format(total.TotalBytes)));
    }
  }

  private async Task<bool> RunFileActionAsync(Func<string, Task> action)
  {
    if (SelectedEntry is null) return false;
    var path = SelectedEntry.FullPath;
    Notice = string.Empty;
    try { await action(path); return true; }
    catch (Exception exception) { Notice = exception.Message; return false; }
  }
}
