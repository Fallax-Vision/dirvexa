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
    public ControlledScanner Scanner { get; }
    public MainWindowViewModel ViewModel { get; }
    public UiFixture()
    {
      var paths = new AppPaths(Data.Path);
      Repository = new(paths);
      Scanner = new(Repository);
      ViewModel = new(Scanner, Repository, new(paths), paths, new TestFileActions(), new TestUpdates(),
        SemanticVersion.Parse("0.4.0"), AppDistribution.Portable, () => Task.FromResult<string?>(null),
        _ => { }, new(paths));
    }
    public void Dispose() { Data.Dispose(); Root.Dispose(); }
  }

  private sealed class TestFileActions : IPlatformFileActions
  {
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
