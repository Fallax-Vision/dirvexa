using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Dirvexa.Core;

namespace Dirvexa.App.ViewModels;

public enum ResultMode { Browse, LargestFiles, LargestFolders, FileAge, Extensions, Treemap }

public sealed record ViewChoice(ResultMode Mode, string Label)
{
  public override string ToString() => Label;
}

public sealed record MapTile(MapItem Item, double Fraction)
{
  public bool Folder => Item.Kind == EntryKind.Directory;
  public string Label => Folder ? $"› {Item.Name}" : Item.Name;
  public string Size => $"{ByteFormatter.Format(Item.Bytes)} · {Fraction:P1}";
  public string Details => $"{Item.FullPath}\n{Size}\n" +
    (Folder ? "Explore folder" : Item.Kind is null ? "Browse all items" : "Inspect file");
}

public sealed record Breadcrumb(string Label, string FullPath);
public sealed record StorageRow(StorageGroup Group)
{
  public string Label => Group.Label;
  public string Count => Group.FileCount == 1 ? "1 file" : $"{Group.FileCount:N0} files";
  public string Size => ByteFormatter.Format(Group.Bytes);
  public string Share => Group.Share.ToString("P1");
}

public sealed partial class ResultsViewModel
{
  private DateOnly _snapshotDate;
  private FileFilters? _filters;
  public FilterEditor Editor { get; } = new();
  public IReadOnlyList<ViewChoice> ViewChoices => Choices;
  private static readonly ViewChoice[] Choices =
  [
    new(ResultMode.Browse, "Browse folders"),
    new(ResultMode.Treemap, "Treemap"),
    new(ResultMode.LargestFiles, "Largest files"),
    new(ResultMode.LargestFolders, "Largest folders"),
    new(ResultMode.FileAge, "File age"),
    new(ResultMode.Extensions, "Extensions")
  ];

  [ObservableProperty] private ViewChoice _selectedView = Choices[0];
  [ObservableProperty] private bool _editingFilters;
  [ObservableProperty] private IReadOnlyList<Breadcrumb> _breadcrumbs = [];
  [ObservableProperty] private IReadOnlyList<StorageRow> _groups = [];
  [ObservableProperty] private FolderNodeViewModel? _selectedNode;

  [ObservableProperty] private IReadOnlyList<MapTile> _tiles = [];
  public bool IsMap => SelectedView.Mode == ResultMode.Treemap;
  public bool IsBrowsing => SelectedView.Mode == ResultMode.Browse;
  public bool LargestFiles => SelectedView.Mode == ResultMode.LargestFiles;
  public bool LargestFolders => SelectedView.Mode == ResultMode.LargestFolders;
  public bool IsBreakdown => SelectedView.Mode is ResultMode.FileAge or ResultMode.Extensions;
  public bool ShowFolderTree => IsTreeVisible && IsBrowsing;
  public bool CanBrowseEntry => SelectedEntry?.Entry.Kind == EntryKind.Directory;
  public bool ShowBreadcrumbs => IsMap || IsBrowsing && string.IsNullOrWhiteSpace(_displayedQuery?.SearchText) && _filters is null;
  public string FilterLabel => _filters is null ? "Filters" : "Filters •";
  public string ScopeLabel => SelectedView.Mode switch
  {
    ResultMode.LargestFolders => "All folders · Includes nested files",
    ResultMode.FileAge => $"Last modified · As of {_snapshotDate:MMM d, yyyy}",
    ResultMode.Extensions => "All folders · By extension",
    ResultMode.LargestFiles => "All folders · Largest first",
    _ => "All folders · Matching files and paths"
  };

  partial void OnSelectedViewChanged(ViewChoice value)
  {
    OnPropertyChanged(nameof(ShowCsv));
    OnPropertyChanged(nameof(IsMap));
    OnPropertyChanged(nameof(IsBrowsing));
    OnPropertyChanged(nameof(LargestFiles));
    OnPropertyChanged(nameof(LargestFolders));
    OnPropertyChanged(nameof(IsBreakdown));
    OnPropertyChanged(nameof(ShowFolderTree));
    OnPropertyChanged(nameof(ScopeLabel));
    OnPropertyChanged(nameof(ShowBreadcrumbs));
    if (!_resettingFilters) _ = ApplyFiltersAsync();
  }

  private void SetMode(ResultMode mode)
  {
    _resettingFilters = true;
    SelectedView = ViewChoices.First(choice => choice.Mode == mode);
    _resettingFilters = false;
  }

  private void SetFilters(FileFilters? filters)
  {
    _filters = filters;
    OnPropertyChanged(nameof(FilterLabel));
    OnPropertyChanged(nameof(ShowBreadcrumbs));
  }

  [RelayCommand]
  private void EditFilters()
  {
    Editor.Load(_filters);
    EditingFilters = true;
  }

  [RelayCommand]
  private void CancelFilters() => EditingFilters = false;

  [RelayCommand]
  private void ResetEditor() => Editor.Load(null);

  [RelayCommand]
  private async Task SaveFiltersAsync()
  {
    if (!Editor.TryApply(out var filters)) return;
    SetFilters(filters);
    EditingFilters = false;
    await ApplyFiltersAsync();
  }

  [RelayCommand]
  private async Task InspectGroupAsync(StorageRow? row)
  {
    if (row is null || IsLoading || !Groups.Contains(row)) return;
    SetFilters(row.Group.Filters);
    SetMode(ResultMode.LargestFiles);
    await ApplyFiltersAsync();
  }

  [RelayCommand]
  private Task FollowBreadcrumbAsync(Breadcrumb? crumb) =>
    crumb is not null && Breadcrumbs.Contains(crumb) ? BrowseAsync(crumb.FullPath) : Task.CompletedTask;

  [RelayCommand]
  private Task BrowseEntryAsync() => CanBrowseEntry ? BrowseAsync(SelectedEntry!.FullPath) : Task.CompletedTask;

  [RelayCommand]
  private async Task InspectTileAsync(MapTile? tile)
  {
    if (!IsMap || IsLoading || tile is null || !Tiles.Contains(tile)) return;
    if (tile.Folder)
    {
      await BrowseAsync(tile.Item.FullPath);
      return;
    }
    SetMode(ResultMode.Browse);
    await ResetSearchAsync(tile.Item.Kind == EntryKind.File ? tile.Item.FullPath : null);
    if (IsBrowsing && SearchText == tile.Item.FullPath)
      SelectedEntry = Entries.FirstOrDefault(entry => entry.FullPath == tile.Item.FullPath);
  }

  [RelayCommand]
  private Task BrowseListAsync()
  {
    SetMode(ResultMode.Browse);
    return ResetSearchAsync(null);
  }

  private async Task BrowseAsync(string path)
  {
    var relative = Path.GetRelativePath(RootPath, path);
    if (Path.IsPathRooted(relative) || relative == ".." || relative.StartsWith($"..{Path.DirectorySeparatorChar}", StringComparison.Ordinal)) return;
    if (!IsMap) SetMode(ResultMode.Browse);
    if (SelectedNode?.FullPath != path) SelectedNode = null;
    SelectedFolderPath = path;
    SearchText = string.Empty;
    SetFilters(null);
    await ApplyFiltersAsync();
  }

  private void UpdateBreadcrumbs()
  {
    if (SelectedFolderPath.Length == 0 || RootPath.Length == 0) { Breadcrumbs = []; return; }
    var path = RootPath;
    var items = new List<Breadcrumb> { new(Title, path) };
    var relative = Path.GetRelativePath(path, SelectedFolderPath);
    if (relative != ".")
    {
      foreach (var name in relative.Split(Path.DirectorySeparatorChar))
      {
        path = Path.Combine(path, name);
        items.Add(new Breadcrumb(name, path));
      }
    }
    Breadcrumbs = items;
  }
}
