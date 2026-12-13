using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Dirvexa.App.Infrastructure;
using Dirvexa.App.ViewModels;
using Dirvexa.App.Views;
using Dirvexa.Core;

[assembly: AvaloniaTestApplication(typeof(Dirvexa.Tests.TestAppBuilder))]

namespace Dirvexa.Tests;

public static class TestAppBuilder
{
  public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<Dirvexa.App.App>()
    .UseSkia().WithInterFont().UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false });
}

public sealed class UiBehaviorTests
{
  [AvaloniaTheory]
  [InlineData("Light", 960, 640)]
  [InlineData("Dark", 1180, 760)]
  [InlineData("System", 960, 640)]
  public async Task PagesRenderAndDialogsKeepKeyboardFocus(string theme, int width, int height)
  {
    using var fixture = new UiFixture();
    Application.Current!.RequestedThemeVariant = theme == "Light" ? ThemeVariant.Light : theme == "Dark" ? ThemeVariant.Dark : ThemeVariant.Default;
    var vm = fixture.ViewModel;
    var window = new MainWindow { DataContext = vm, Width = width, Height = height };
    window.Show();
    try
    {
      await vm.InitializeAsync();
      Assert.True(vm.IsReady);
      Capture(window, $"scan-{theme}");
      await vm.ScanLanding.ToggleDrivesCommand.ExecuteAsync(null);
      Assert.Equal(2, vm.ScanLanding.Drives.Count);
      Assert.Equal(388L << 30, vm.ScanLanding.Drives[0].Drive.Used);
      vm.ScanLanding.ChooseDriveCommand.Execute(vm.ScanLanding.Drives[1]);
      Assert.Equal(@"D:\", vm.ScanLanding.PathInput);
      Assert.False(fixture.Scanner.Started.Task.IsCompleted);
      Capture(window, $"drives-{theme}");
      await vm.ScanLanding.ToggleDrivesCommand.ExecuteAsync(null);
      Assert.Empty(vm.ScanLanding.Drives);
      await vm.NavigateSettingsCommand.ExecuteAsync(null);
      Capture(window, $"settings-{theme}");
      Assert.Same(vm.Settings, vm.CurrentPage);
      Assert.All(window.GetVisualDescendants().OfType<Button>().Where(b => b.IsEffectivelyVisible && b.Command is not null && !b.Classes.Contains("caption")), b => Assert.True(b.Bounds.Height >= 34));
      var clear = vm.Settings.ClearHistoryCommand.ExecuteAsync(null);
      Dispatcher.UIThread.RunJobs();
      Assert.True(vm.IsDialogOpen);
      var cancel = window.FindControl<Button>("DialogCancelButton")!;
      Assert.Same(cancel, window.FocusManager!.GetFocusedElement());
      for (var i = 0; i < 8; i++) window.KeyPress(Key.Tab, RawInputModifiers.None, PhysicalKey.Tab, null);
      Assert.IsType<Button>(window.FocusManager.GetFocusedElement());
      var focused = (Button)window.FocusManager.GetFocusedElement()!;
      Assert.Contains(focused.Content?.ToString(), new[] { "Cancel", "Delete" });
      Capture(window, $"dialog-{theme}");
      window.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
      await clear;
      Assert.False(vm.IsDialogOpen);
      await vm.NavigateHistoryCommand.ExecuteAsync(null);
      Capture(window, $"history-{theme}");
    }
    finally { window.Close(); }
  }

  [AvaloniaTheory]
  [InlineData(false)]
  [InlineData(true)]
  public async Task CloseWaitsForPartialKeepOrDiscard(bool discard)
  {
    using var fixture = new UiFixture();
    var vm = fixture.ViewModel;
    await vm.InitializeAsync();
    vm.ScanLanding.PathInput = fixture.Root.Path;
    var start = vm.ScanLanding.StartCommand.ExecuteAsync(null);
    await fixture.Scanner.Started.Task;
    await vm.NavigateHistoryCommand.ExecuteAsync(null);
    Assert.True(vm.IsScanRunning);
    vm.NavigateScanCommand.Execute(null);
    Assert.IsType<ProgressViewModel>(vm.CurrentPage);
    var close = vm.HandleCloseRequestAsync();
    Assert.True(vm.IsDialogOpen);
    if (discard) vm.ChooseDialogSecondaryCommand.Execute(null);
    else vm.ChooseDialogPrimaryCommand.Execute(null);
    Assert.True(await close);
    await start;
    Assert.False(vm.IsScanRunning);
    var saved = await fixture.Repository.GetScanAsync(fixture.Scanner.ScanId);
    if (discard) Assert.Null(saved);
    else Assert.Equal(ScanStatus.CanceledPartial, saved!.Status);
  }

  [AvaloniaTheory]
  [InlineData("delete")]
  [InlineData("history")]
  [InlineData("settings")]
  public async Task RemovedSnapshotsLeaveRecentScansAndTheOpenWorkspace(string action)
  {
    using var fixture = new UiFixture();
    var vm = fixture.ViewModel;
    await vm.InitializeAsync();
    vm.ScanLanding.PathInput = fixture.Root.Path;
    var start = vm.ScanLanding.StartCommand.ExecuteAsync(null);
    await fixture.Scanner.Started.Task;
    var cancel = Assert.IsType<ProgressViewModel>(vm.CurrentPage).CancelCommand.ExecuteAsync(null);
    vm.ChooseDialogPrimaryCommand.Execute(null);
    await cancel;
    await start;
    Assert.Same(vm.Results, vm.CurrentPage);
    var recent = Assert.Single(vm.ScanLanding.RecentScans);
    await vm.NavigateHistoryCommand.ExecuteAsync(null);
    var saved = Assert.Single(vm.History.Scans);
    Assert.Equal(recent.Id, saved.Id);
    if (action == "settings") await vm.NavigateSettingsCommand.ExecuteAsync(null);
    var remove = action switch
    {
      "delete" => vm.History.DeleteCommand.ExecuteAsync(saved),
      "history" => vm.History.ClearCommand.ExecuteAsync(null),
      _ => vm.Settings.ClearHistoryCommand.ExecuteAsync(null)
    };
    vm.ChooseDialogPrimaryCommand.Execute(null);
    await remove;
    Assert.Empty(await fixture.Repository.GetHistoryAsync());
    vm.NavigateScanCommand.Execute(null);
    Assert.Same(vm.ScanLanding, vm.CurrentPage);
    Assert.Empty(vm.ScanLanding.RecentScans);
    Assert.Empty(vm.History.Scans);
    Assert.Empty(vm.Results.FolderRoots);
    Assert.Empty(vm.Results.RootPath);
  }

  [AvaloniaFact]
  public async Task ResultsFiltersResetSelectionAndReportClipboardFailure()
  {
    using var fixture = new UiFixture();
    await fixture.Repository.InitializeAsync();
    var id = await fixture.Repository.CreateScanAsync(fixture.Root.Path, "Test data", DateTimeOffset.UtcNow, default);
    var longPath = Path.Combine(fixture.Root.Path, new string('a', 180), new string('b', 100), "notes.txt");
    await fixture.Repository.AppendBatchAsync(id, [new(fixture.Root.Path, longPath, "notes.txt", ".txt", EntryKind.File, FileCategory.Documents, 12, DateTimeOffset.UtcNow, false)], [], default);
    var vm = fixture.ViewModel.Results;
    await vm.LoadAsync(id);
    Assert.Single(vm.Entries);
    vm.SelectedEntry = vm.Entries[0];
    await vm.CopyPathCommand.ExecuteAsync(null);
    Assert.Equal("Clipboard unavailable in test", vm.Notice);
    vm.SearchText = "missing";
    await vm.ApplyFiltersCommand.ExecuteAsync(null);
    Assert.Empty(vm.Entries);
    Assert.Null(vm.SelectedEntry);
    await vm.LoadAsync(id);
    Assert.Equal(string.Empty, vm.SearchText);
    Assert.Single(vm.Entries);
    var window = new MainWindow { DataContext = fixture.ViewModel, Width = 960, Height = 640 };
    fixture.ViewModel.IsReady = true;
    fixture.ViewModel.IsInitializing = false;
    fixture.ViewModel.CurrentPage = vm;
    window.Show();
    try
    {
      vm.SelectedEntry = vm.Entries[0];
      Capture(window, "results-minimum");
      var selectedPath = Assert.Single(window.GetVisualDescendants().OfType<TextBlock>(),
        label => label.Text == longPath && Equals(ToolTip.GetTip(label), longPath));
      Assert.True(selectedPath.IsEffectivelyVisible);
    }
    finally { window.Close(); }

    vm.SelectedEntry = vm.Entries[0];
    await Assert.ThrowsAsync<InvalidOperationException>(() => vm.LoadAsync(Guid.NewGuid()));
    Assert.False(vm.IsLoading);
    Assert.Null(vm.SelectedEntry);
    Assert.Empty(vm.Entries);
    Assert.Empty(vm.FolderRoots);
    Assert.Empty(vm.RootPath);
  }

  [AvaloniaTheory]
  [InlineData("Light")]
  [InlineData("Dark")]
  [InlineData("System")]
  public async Task CompareLargestAndExportWorkAtMinimumSize(string theme)
  {
    using var fixture = new UiFixture();
    var vm = fixture.ViewModel;
    var repo = fixture.Repository;
    var root = fixture.Root.Path;
    var sub = Path.Combine(root, "nested");
    var now = DateTimeOffset.UtcNow;
    Application.Current!.RequestedThemeVariant = theme == "Light" ? ThemeVariant.Light :
      theme == "Dark" ? ThemeVariant.Dark : ThemeVariant.Default;
    await vm.InitializeAsync();
    var older = await repo.CreateScanAsync(root, "Example", now.AddDays(-1), TestContext.Current.CancellationToken);
    await repo.AppendBatchAsync(older, [new(root, Path.Combine(root, "small.txt"), "small.txt", ".txt",
      EntryKind.File, FileCategory.Documents, 20, now, false)], [], TestContext.Current.CancellationToken);
    await repo.FinalizeScanAsync(older, ScanStatus.CanceledPartial,
      new(20, 1, 0, 0, 0, 1, [new(FileCategory.Documents, 1, 20)]), now.AddDays(-1), TestContext.Current.CancellationToken);
    var newer = await repo.CreateScanAsync(root, "Example", now, TestContext.Current.CancellationToken);
    await repo.AppendBatchAsync(newer, [
      new(root, sub, "nested", "", EntryKind.Directory, FileCategory.Other, 0, now, false),
      new(root, Path.Combine(root, "small.txt"), "small.txt", ".txt", EntryKind.File, FileCategory.Documents, 12, now, false),
      new(sub, Path.Combine(sub, "large.jpg"), "large.jpg", ".jpg", EntryKind.File, FileCategory.Images, 1500, now, true)
    ], [], TestContext.Current.CancellationToken);
    await repo.FinalizeScanAsync(newer, ScanStatus.Completed, new(1512, 2, 1, 1, 0, 0,
      [new(FileCategory.Documents, 1, 12), new(FileCategory.Images, 1, 1500)]), now, TestContext.Current.CancellationToken);
    var other = await repo.CreateScanAsync(sub, "Nested", now.AddDays(-2), TestContext.Current.CancellationToken);
    await repo.FinalizeScanAsync(other, ScanStatus.Completed, new(0, 0, 0, 0, 0, 0, []), now.AddDays(-2), TestContext.Current.CancellationToken);

    var window = new MainWindow { DataContext = vm, Width = 960, Height = 640 };
    window.Show();
    try
    {
      if (theme == "Dark") window.SetRenderScaling(1.5);
      await vm.NavigateHistoryCommand.ExecuteAsync(null);
      Capture(window, $"rescan-{theme}");
      vm.History.CompareCommand.Execute(null);
      var compare = Assert.IsType<ComparisonViewModel>(vm.History.Comparison);
      Assert.Equal(older, compare.Before!.Scan.Id);
      Assert.Equal(newer, compare.After!.Scan.Id);
      Assert.Contains("Incomplete", compare.Warning);
      Assert.Contains("+1 file ", compare.Summary);
      Assert.Contains("+1 folder", compare.Summary);
      Assert.Equal(1500, compare.Rows[0].Delta);
      Assert.Equal(-8, compare.Rows[^1].Delta);
      Capture(window, $"compare-{theme}");
      await compare.FilesCommand.ExecuteAsync(null);
      Assert.Equal(Path.Combine("nested", "large.jpg"), compare.Rows[0].Label);
      Assert.Equal(Path.Combine(sub, "large.jpg"), compare.Rows[0].FullPath);
      Assert.Equal("Added", compare.Rows[0].Change);
      Assert.Equal("Shrank", compare.Rows[1].Change);
      Capture(window, $"changes-{theme}");
      await compare.FoldersCommand.ExecuteAsync(null);
      Assert.Equal(1500, Assert.Single(compare.Rows).Delta);
      Assert.Equal("nested", compare.Rows[0].Label);
      Capture(window, $"growth-{theme}");
      compare.ChartCommand.Execute(null);
      Assert.Equal(new[] { older, newer }, compare.Trend.Select(p => p.Scan.Id));
      Assert.True(compare.Trend[0].Incomplete);
      Assert.Equal(1, compare.Trend[1].Fraction);
      Assert.Equal(ComparisonRow.SignedBytes(1492), compare.Trend[1].Difference);
      Capture(window, $"chart-{theme}");
      compare.After = compare.Choices[^1];
      Assert.True(compare.ShowTrend);
      Assert.Equal(0, Assert.Single(compare.Trend).Fraction);
      Assert.Contains("again", compare.Message);
      compare.After = compare.Choices[0];
      compare.CategoriesCommand.Execute(null);
      compare.Before = compare.Choices[^1];
      Assert.False(compare.CanCompareFiles);
      Assert.Contains("Different roots", compare.Warning);
      compare.Before = compare.After;
      Assert.Empty(compare.Rows);
      Assert.False(compare.CanCompareFiles);
      vm.History.CloseComparisonCommand.Execute(null);
      await vm.History.OpenCommand.ExecuteAsync(vm.History.Scans[0]);
      var results = vm.Results;
      Assert.Equal(2, results.Entries.Count);
      results.SelectedEntry = results.Entries[0];
      await results.ToggleLargestCommand.ExecuteAsync(null);
      Assert.Null(results.SelectedEntry);
      Assert.Equal(new[] { "large.jpg", "small.txt" }, results.Entries.Select(entry => entry.Name));
      Assert.False(results.ShowFolderTree);
      Capture(window, $"largest-{theme}");
      var export = Assert.Single(window.GetVisualDescendants().OfType<Button>(),
        b => b.IsEffectivelyVisible && Equals(b.Content, "Export CSV"));
      Assert.True(export.IsEffectivelyEnabled);
      Assert.True(export.Focus());
      Assert.Same(export, window.FocusManager!.GetFocusedElement());
      window.KeyPress(Key.Tab, RawInputModifiers.None, PhysicalKey.Tab, null);
      Assert.NotSame(export, window.FocusManager.GetFocusedElement());
      results.SearchText = "large";
      await results.ApplyFiltersCommand.ExecuteAsync(null);
      Assert.Single(results.Entries);
      results.SearchText = "unsubmitted text";
      await results.ExportCsvCommand.ExecuteAsync(null);
      Assert.True(results.CanExport);
      fixture.Actions.CsvPath = Path.Combine(root, "saved.csv");
      await results.ExportCsvCommand.ExecuteAsync(null);
      var csv = await File.ReadAllTextAsync(fixture.Actions.CsvPath, TestContext.Current.CancellationToken);
      Assert.Contains("large.jpg", csv);
      Assert.DoesNotContain("small.txt", csv);
      await results.ExportCsvCommand.ExecuteAsync(null);
      Assert.Contains("new .csv", results.Notice);
      await results.ClearSearchCommand.ExecuteAsync(null);
      await results.ToggleLargestCommand.ExecuteAsync(null);
      Assert.Contains(results.Entries, item => item.Name == "nested");
      Assert.DoesNotContain(results.Entries, item => item.Name == "large.jpg");
      results.SelectedEntry = results.Entries.Single(item => item.Name == "nested");
      await results.BrowseEntryCommand.ExecuteAsync(null);
      Assert.Equal(sub, results.SelectedFolderPath);
      Assert.Equal(2, results.Breadcrumbs.Count);
      Capture(window, $"breadcrumbs-{theme}");
      await results.FollowBreadcrumbCommand.ExecuteAsync(results.Breadcrumbs[0]);
      Assert.Equal(root, results.SelectedFolderPath);
      Assert.Single(results.Breadcrumbs);
      Assert.Null(results.SelectedEntry);

      async Task SwitchView(ResultMode mode)
      {
        var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        void Loaded(object? sender, System.ComponentModel.PropertyChangedEventArgs args)
        {
          if (args.PropertyName == nameof(results.IsLoading) && !results.IsLoading) done.TrySetResult();
        }
        results.PropertyChanged += Loaded;
        try
        {
          results.SelectedView = results.ViewChoices.Single(view => view.Mode == mode);
          await done.Task.WaitAsync(TimeSpan.FromSeconds(20), TestContext.Current.CancellationToken);
        }
        finally { results.PropertyChanged -= Loaded; }
      }

      await SwitchView(ResultMode.Treemap);
      Assert.Equal(2, results.Tiles.Count);
      Assert.False(results.CanExport);
      Capture(window, $"map-{theme}");
      var buttons = window.GetVisualDescendants().OfType<Button>().Where(b => b.Classes.Contains("tile")).ToArray();
      Assert.Equal(2, buttons.Length);
      Assert.All(buttons, b => Assert.True(b.Bounds.Width >= 36 && b.Bounds.Height >= 36));
      Assert.True(buttons[0].Focus());
      await results.InspectTileCommand.ExecuteAsync(results.Tiles[0]);
      Assert.Equal(sub, results.SelectedFolderPath);
      Assert.Equal("large.jpg", Assert.Single(results.Tiles).Item.Name);
      await results.FollowBreadcrumbCommand.ExecuteAsync(results.Breadcrumbs[0]);
      Assert.True(results.IsMap);
      await results.InspectTileCommand.ExecuteAsync(results.Tiles[1]);
      Assert.Equal("small.txt", results.SelectedEntry?.Name);
      fixture.Actions.PdfPath = Path.Combine(root, "report.pdf");
      await results.ExportPdfCommand.ExecuteAsync(null);
      Assert.Contains("Saved full", results.Notice);
      Assert.True(File.Exists(fixture.Actions.PdfPath));
      await results.ExportPdfCommand.ExecuteAsync(null);
      Assert.Contains("new .pdf", results.Notice);
      await results.ClearSearchCommand.ExecuteAsync(null);
      await SwitchView(ResultMode.LargestFolders);
      Assert.Equal(1500, Assert.Single(results.Entries).Entry.SizeBytes);
      Capture(window, $"folder-sizes-{theme}");
      await SwitchView(ResultMode.FileAge);
      Assert.Equal(2, Assert.Single(results.Groups).Group.FileCount);
      Capture(window, $"age-{theme}");
      await SwitchView(ResultMode.Extensions);
      Assert.Equal(".jpg", results.Groups[0].Label);
      Capture(window, $"extensions-{theme}");
      var bars = window.GetVisualDescendants().OfType<ProgressBar>()
        .Where(bar => bar.IsEffectivelyVisible && bar.Maximum == 1).ToArray();
      Assert.Equal(2, bars.Length);
      Assert.All(bars, bar =>
      {
        var grid = Assert.IsType<Grid>(bar.Parent);
        var label = grid.Children.Single(control => Grid.GetColumn(control) == 2);
        Assert.True(bar.Bounds.Right <= label.Bounds.Left);
      });
      await results.InspectGroupCommand.ExecuteAsync(results.Groups[0]);
      Assert.Equal("large.jpg", Assert.Single(results.Entries).Name);
      results.EditFiltersCommand.Execute(null);
      Assert.Equal(".jpg", results.Editor.Extension);
      results.Editor.Minimum = "2 KB";
      results.Editor.Maximum = "1 KB";
      await results.SaveFiltersCommand.ExecuteAsync(null);
      Assert.True(results.EditingFilters);
      Assert.NotEmpty(results.Editor.Error);
      Capture(window, $"filters-{theme}");
      results.Editor.Minimum = "1 KB";
      results.Editor.Maximum = "2 KB";
      await results.SaveFiltersCommand.ExecuteAsync(null);
      Assert.False(results.EditingFilters);
      Assert.Single(results.Entries);
      await results.ClearSearchCommand.ExecuteAsync(null);
      Assert.Equal(2, results.Entries.Count);
    }
    finally { window.Close(); }
  }

  [AvaloniaTheory]
  [InlineData(true)]
  [InlineData(false)]
  public async Task RescanUsesOriginalRootAndCloseWaitsForDiscard(bool fromHistory)
  {
    using var fixture = new UiFixture();
    var token = TestContext.Current.CancellationToken;
    var vm = fixture.ViewModel;
    await vm.InitializeAsync();
    var saved = await fixture.Repository.CreateScanAsync(fixture.Root.Path, "Saved", DateTimeOffset.UtcNow, token);
    await fixture.Repository.FinalizeScanAsync(saved, ScanStatus.Completed, new(0, 0, 0, 0, 0, 0, []), DateTimeOffset.UtcNow, token);
    await vm.NavigateHistoryCommand.ExecuteAsync(null);
    var item = Assert.Single(vm.History.Scans);
    if (!fromHistory) await vm.History.OpenCommand.ExecuteAsync(item);
    var rescan = fromHistory ? vm.History.RescanCommand.ExecuteAsync(item) : vm.Results.RescanCommand.ExecuteAsync(null);
    await fixture.Scanner.Started.Task.WaitAsync(TimeSpan.FromSeconds(20), token);
    Assert.Equal(fixture.Root.Path, Assert.IsType<ProgressViewModel>(vm.CurrentPage).RootPath);
    Assert.NotEqual(saved, fixture.Scanner.ScanId);
    var close = vm.HandleCloseRequestAsync();
    vm.ChooseDialogSecondaryCommand.Execute(null);
    Assert.True(await close);
    await rescan;
    Assert.False(vm.IsScanRunning);
    Assert.Equal(saved, Assert.Single(await fixture.Repository.GetHistoryAsync(token)).Id);
  }

  [AvaloniaFact]
  public async Task MissingRescanFolderOffersCorrectionWithoutLosingHistory()
  {
    using var fixture = new UiFixture();
    var token = TestContext.Current.CancellationToken;
    var vm = fixture.ViewModel;
    await vm.InitializeAsync();
    var missing = Path.Combine(fixture.Root.Path, "missing");
    var id = await fixture.Repository.CreateScanAsync(missing, "Saved", DateTimeOffset.UtcNow, token);
    await fixture.Repository.FinalizeScanAsync(id, ScanStatus.Completed, new(0, 0, 0, 0, 0, 0, []), DateTimeOffset.UtcNow, token);
    await vm.NavigateHistoryCommand.ExecuteAsync(null);
    await vm.History.RescanCommand.ExecuteAsync(Assert.Single(vm.History.Scans));
    Assert.Same(vm.ScanLanding, vm.CurrentPage);
    Assert.True(vm.ScanLanding.HasError);
    Assert.False(fixture.Scanner.Started.Task.IsCompleted);
    Assert.Equal(id, Assert.Single(await fixture.Repository.GetHistoryAsync(token)).Id);
  }

  [AvaloniaFact]
  public async Task TreemapKeepsSmallTargetsAccessibleAndOpensGroupedItemsInList()
  {
    using var fixture = new UiFixture();
    var token = TestContext.Current.CancellationToken;
    var vm = fixture.ViewModel;
    await vm.InitializeAsync();
    var root = fixture.Root.Path;
    var now = DateTimeOffset.UtcNow;
    var id = await fixture.Repository.CreateScanAsync(root, "Example", now, token);
    var entries = Enumerable.Range(1, 20).Select(i =>
    {
      var name = $"Recording {i}.wav";
      return new ScanEntryDraft(root, Path.Combine(root, name), name, ".wav", EntryKind.File,
        FileCategory.Audio, (long)i * i * i * 1024, now, false);
    }).ToArray();
    var bytes = entries.Sum(e => e.SizeBytes);
    await fixture.Repository.AppendBatchAsync(id, entries, [], token);
    await fixture.Repository.FinalizeScanAsync(id, ScanStatus.Completed,
      new(bytes, 20, 0, 0, 0, 0, [new(FileCategory.Audio, 20, bytes)]), now, token);
    await vm.NavigateHistoryCommand.ExecuteAsync(null);
    await vm.History.OpenCommand.ExecuteAsync(Assert.Single(vm.History.Scans));
    var window = new MainWindow { DataContext = vm, Width = 960, Height = 640 };
    window.Show();
    try
    {
      var results = vm.Results;
      results.SelectedView = results.ViewChoices.Single(v => v.Mode == ResultMode.Treemap);
      await results.ApplyFiltersCommand.ExecuteAsync(null);
      Capture(window, "map-dense");
      var buttons = window.GetVisualDescendants().OfType<Button>().Where(b => b.Classes.Contains("tile")).ToArray();
      Assert.Equal(13, buttons.Length);
      Assert.All(buttons, button => Assert.True(button.Bounds.Width >= 95 && button.Bounds.Height >= 36));
      Assert.Null(results.Tiles[^1].Item.Kind);
      await results.InspectTileCommand.ExecuteAsync(results.Tiles[^1]);
      Assert.True(results.IsBrowsing);
      Assert.Equal(20, results.Entries.Count);
    }
    finally { window.Close(); }
  }

  private static void Capture(Window window, string name)
  {
    Dispatcher.UIThread.RunJobs();
    window.UpdateLayout();
    AvaloniaHeadlessPlatform.ForceRenderTimerTick();
    using var frame = window.CaptureRenderedFrame();
    Assert.NotNull(frame);
    // Stable filenames replace prior captures instead of accumulating run history.
    var root = new DirectoryInfo(AppContext.BaseDirectory);
    while (root is not null && !File.Exists(Path.Combine(root.FullName, "Dirvexa.slnx"))) root = root.Parent;
    Assert.NotNull(root);
    var output = Path.Combine(root.FullName, "artifacts", "qa");
    Directory.CreateDirectory(output);
    frame.Save(Path.Combine(output, name + ".png"), Avalonia.Media.Imaging.PngBitmapEncoderOptions.Default);
  }

  private sealed class UiFixture : IDisposable
  {
    public TemporaryDirectory Root { get; } = TemporaryDirectory.Create();
    private TemporaryDirectory Data { get; } = TemporaryDirectory.Create();
    public SqliteScanRepository Repository { get; }
    public TestFileActions Actions { get; } = new();
    public ControlledScanner Scanner { get; }
    public MainWindowViewModel ViewModel { get; }
    public UiFixture()
    {
      var paths = new AppPaths(Data.Path);
      Repository = new(paths);
      Scanner = new(Repository);
      ViewModel = new(Scanner, Repository, new(paths), paths, Actions, new TestUpdates(),
        SemanticVersion.Parse("0.7.0"), AppDistribution.Portable, () => Task.FromResult<string?>(null),
        _ => { }, new(paths));
    }
    public void Dispose() { Data.Dispose(); Root.Dispose(); }
  }

  private sealed class TestFileActions : IPlatformFileActions
  {
    public Task<IReadOnlyList<DriveSpace>> GetLocalDrivesAsync() =>
      Task.FromResult<IReadOnlyList<DriveSpace>>([new(@"C:\", 512L << 30, 124L << 30), new(@"D:\", 1L << 40, 720L << 30)]);
    public string? PdfPath { get; set; }
    public Task<string?> PickPdfPathAsync() => Task.FromResult(PdfPath);
    public string? CsvPath { get; set; }
    public Task<string?> PickCsvPathAsync() => Task.FromResult(CsvPath);
    public Task CopyPathAsync(string path) => Task.FromException(new InvalidOperationException("Clipboard unavailable in test"));
    public Task OpenAsync(string path) => Task.CompletedTask;
    public Task RevealAsync(string path) => Task.CompletedTask;
    public Task OpenUriAsync(Uri uri) => Task.CompletedTask;
  }

  private sealed class TestUpdates : IUpdateService
  {
    public Task<UpdateCheckResult> CheckAsync(CancellationToken cancellationToken = default) => throw new NotSupportedException();
  }

  private sealed class ControlledScanner(IScanRepository repository) : IScanService
  {
    public TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public Guid ScanId { get; private set; }
    public async Task<ScanOutcome> StartAsync(ScanRequest request, IProgress<ScanProgress>? progress, CancellationToken cancellationToken = default)
    {
      ScanId = await repository.CreateScanAsync(request.RootPath, "Test scan", DateTimeOffset.UtcNow, default);
      Started.SetResult();
      try { await Task.Delay(Timeout.Infinite, cancellationToken); }
      catch (OperationCanceledException) { }
      var totals = new ScanTotals(0, 0, 0, 0, 0, 0, []);
      await repository.FinalizeScanAsync(ScanId, ScanStatus.CanceledPartial, totals, DateTimeOffset.UtcNow, default);
      return new(ScanId, ScanStatus.CanceledPartial, totals);
    }
  }
}
