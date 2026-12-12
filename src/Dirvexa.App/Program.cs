using Avalonia;

namespace Dirvexa.App;

internal static class Program
{
  private static Mutex? _singleInstance;

  [STAThread]
  public static void Main(string[] args)
  {
    // Keep the old session mutex for compatibility with preceding releases.
    _singleInstance = new Mutex(initiallyOwned: true, @"Local\Dirvexa.Desktop.SingleInstance", out var createdNew);
    if (!createdNew) return;

    try
    {
      using var ownership = AcquireDataOwnership();
      if (ownership is null) return;
      BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
    }
    finally
    {
      _singleInstance.ReleaseMutex();
      _singleInstance.Dispose();
    }
  }

  private static FileStream? AcquireDataOwnership()
  {
    var paths = new Infrastructure.AppPaths();
    var lockPath = Path.Combine(paths.Root, ".instance.lock");
    if (File.Exists(lockPath) && (File.GetAttributes(lockPath) & FileAttributes.ReparsePoint) != 0)
      throw new IOException("The instance lock cannot be a reparse point.");
    try { return new FileStream(lockPath, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None); }
    catch (IOException) { return null; }
  }

  public static AppBuilder BuildAvaloniaApp() =>
    AppBuilder.Configure<App>()
      .UsePlatformDetect()
      .With(new Win32PlatformOptions
      {
        RenderingMode =
        [
          Win32RenderingMode.AngleEgl,
          Win32RenderingMode.Software
        ],
        CompositionMode =
        [
          Win32CompositionMode.WinUIComposition,
          Win32CompositionMode.DirectComposition,
          Win32CompositionMode.RedirectionSurface
        ],
        ShouldRenderOnUIThread = false
      })
      .WithInterFont()
      .LogToTrace();
}
