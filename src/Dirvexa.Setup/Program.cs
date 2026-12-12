using System.Diagnostics;
using System.IO.Compression;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using Microsoft.Win32;

namespace Dirvexa.Setup;

internal static class Program
{
  private const string SetupMutexName = @"Local\FallaxVision.Dirvexa.Setup";

  [STAThread]
  private static int Main(string[] args)
  {
    Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
    Application.EnableVisualStyles();
    Application.SetCompatibleTextRenderingDefault(false);

    try
    {
      if (args.Contains("--verify-package", StringComparer.OrdinalIgnoreCase))
      {
        InstallerEngine.VerifyEmbeddedPayload();
        return 0;
      }

      if (args.Contains("--uninstall-worker", StringComparer.OrdinalIgnoreCase))
      {
        InstallerEngine.ValidateUninstallWorker();
        try { return RunInteractive(InstallerMode.Uninstall); }
        finally { InstallerEngine.ScheduleWorkerCleanup(); }
      }

      if (args.Contains("--uninstall", StringComparer.OrdinalIgnoreCase))
      {
        InstallerEngine.StartUninstallWorker();
        return 0;
      }

      if (InstallerPaths.IsInstalledLauncher(Environment.ProcessPath))
      {
        InstallerEngine.LaunchInstalledApplication();
        return 0;
      }

      var mode = File.Exists(InstallerPaths.InstalledLauncher)
        ? InstallerMode.Update
        : InstallerMode.Install;
      return RunInteractive(mode);
    }
    catch (Exception exception)
    {
      ModernMessageDialog.ShowError(
        "Dirvexa could not continue",
        exception.Message);
      return 1;
    }
  }

  private static int RunInteractive(InstallerMode mode)
  {
    using var mutex = new Mutex(true, SetupMutexName, out var ownsMutex);
    if (!ownsMutex)
    {
      ModernMessageDialog.ShowInformation(
        "Dirvexa Setup is already open",
        "Finish or close the other setup window before continuing.");
      return 0;
    }

    using var form = new InstallerForm(mode);
    Application.Run(form);
    return form.Succeeded ? 0 : form.Failed ? 1 : 0;
  }

}

internal enum InstallerMode
{
  Install,
  Update,
  Uninstall
}

internal sealed record ShortcutSelection(bool Desktop, bool StartMenu);

internal sealed record InstallProgress(int Percentage, string Status);

internal static class InstallerPaths
{
  private const string ProductFolder = "Dirvexa";

  public static string LocalAppData { get; } = RequiredFolder(Environment.SpecialFolder.LocalApplicationData);
  public static string InstallRoot { get; } = Path.GetFullPath(Path.Combine(LocalAppData, "Programs", ProductFolder));
  public static string DataRoot { get; } = Path.GetFullPath(Path.Combine(LocalAppData, ProductFolder));
  public static string InstalledLauncher { get; } = Path.Combine(InstallRoot, "Dirvexa.exe");
  public static string DesktopShortcut { get; } = Path.Combine(
    RequiredFolder(Environment.SpecialFolder.DesktopDirectory),
    "Dirvexa.lnk");
  public static string StartMenuShortcut { get; } = Path.Combine(
    RequiredFolder(Environment.SpecialFolder.StartMenu),
    "Programs",
    "Dirvexa.lnk");
  public static string LegacyStartMenuFolder { get; } = Path.Combine(
    RequiredFolder(Environment.SpecialFolder.StartMenu),
    "Programs",
    "Dirvexa");
  public static string LegacyStartMenuShortcut { get; } = Path.Combine(
    LegacyStartMenuFolder,
    "Dirvexa.lnk");

  public static bool IsInstalledLauncher(string? candidate) =>
    candidate is not null && PathsEqual(candidate, InstalledLauncher);

  public static bool PathsEqual(string left, string right) =>
    Path.GetFullPath(left).Equals(Path.GetFullPath(right), StringComparison.OrdinalIgnoreCase);

  public static bool IsChild(string root, string candidate)
  {
    var rootPrefix = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
    return Path.GetFullPath(candidate).StartsWith(rootPrefix, StringComparison.OrdinalIgnoreCase);
  }

  public static void EnsureChild(string root, string candidate)
  {
    if (!IsChild(root, candidate))
      throw new InvalidOperationException("A package entry attempted to leave the Dirvexa installation folder.");
  }

  public static void EnsureExact(string expected, string candidate)
  {
    if (!PathsEqual(expected, candidate))
      throw new InvalidOperationException("An installation path did not match Dirvexa's per-user location.");
  }

  public static void ValidateMutableRoot(string root)
  {
    var fullRoot = Path.GetFullPath(root);
    if (!IsChild(LocalAppData, fullRoot))
      throw new InvalidOperationException("Dirvexa's mutable folders must remain under LocalAppData.");

    var current = fullRoot;
    while (!PathsEqual(current, LocalAppData))
    {
      if (Directory.Exists(current) || File.Exists(current))
      {
        var attributes = File.GetAttributes(current);
        if ((attributes & FileAttributes.ReparsePoint) != 0)
          throw new InvalidOperationException("Dirvexa will not install through a symbolic link, junction, or reparse point.");
      }
      current = Path.GetDirectoryName(current)
        ?? throw new InvalidOperationException("Dirvexa could not validate its per-user folder.");
    }
  }

  private static string RequiredFolder(Environment.SpecialFolder folder)
  {
    var path = Environment.GetFolderPath(folder);
    return string.IsNullOrWhiteSpace(path)
      ? throw new InvalidOperationException($"Windows did not provide the {folder} folder.")
      : Path.GetFullPath(path);
  }
}

internal static class InstallerEngine
{
  private const string PayloadResource = "Dirvexa.payload.zip";
  private const string ApplicationExecutable = "Dirvexa.App.exe";
  private const long MaximumExpandedPayloadBytes = 384L * 1024 * 1024;
  private const string UninstallRegistryPath = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\Dirvexa";
  private const string ProductRegistryPath = @"Software\Fallax Vision\Dirvexa";

  public static string Version { get; } = ReadSafeVersion();

  public static string Architecture => RuntimeInformation.ProcessArchitecture switch
  {
    System.Runtime.InteropServices.Architecture.Arm64 => "ARM64",
    System.Runtime.InteropServices.Architecture.X64 => "x64",
    _ => RuntimeInformation.ProcessArchitecture.ToString()
  };

  public static void VerifyEmbeddedPayload()
  {
    using var payload = OpenPayload();
    ValidatePayload(payload);
  }

  public static Task InstallAsync(
    ShortcutSelection shortcuts,
    IProgress<InstallProgress> progress,
    CancellationToken cancellationToken) =>
    Task.Run(() => Install(shortcuts, progress, cancellationToken), cancellationToken);

  public static Task UninstallAsync(
    bool deleteData,
    IProgress<InstallProgress> progress,
    CancellationToken cancellationToken) =>
    Task.Run(() => Uninstall(deleteData, progress, cancellationToken), cancellationToken);

  public static void LaunchInstalledApplication()
  {
    InstallerPaths.ValidateMutableRoot(InstallerPaths.InstallRoot);
    var application = ApplicationPath(Version);
    if (!File.Exists(application))
      throw new FileNotFoundException(
        "The installed application payload is missing. Run the latest Dirvexa setup again to repair it.",
        application);

    Process.Start(new ProcessStartInfo(application)
    {
      UseShellExecute = true,
      WorkingDirectory = Path.GetDirectoryName(application)!
    });
  }

  public static void StartUninstallWorker()
  {
    var current = Environment.ProcessPath
      ?? throw new InvalidOperationException("The setup executable path is unavailable.");
    var temporaryRoot = Path.GetFullPath(Path.Combine(
      Path.GetTempPath(),
      $"Dirvexa-uninstall-{Guid.NewGuid():N}"));
    Directory.CreateDirectory(temporaryRoot);
    var worker = Path.Combine(temporaryRoot, "Dirvexa.Uninstall.exe");
    File.Copy(current, worker, false);
    Process.Start(new ProcessStartInfo(worker, "--uninstall-worker")
    {
      UseShellExecute = true,
      WorkingDirectory = temporaryRoot
    });
  }

  public static void ValidateUninstallWorker()
  {
    var current = Environment.ProcessPath
      ?? throw new InvalidOperationException("The uninstaller path is unavailable.");
    var temporaryRoot = Path.GetFullPath(Path.GetTempPath()).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
    var currentDirectory = Path.GetDirectoryName(Path.GetFullPath(current))
      ?? throw new InvalidOperationException("The uninstaller folder is unavailable.");
    if (!currentDirectory.StartsWith(temporaryRoot, StringComparison.OrdinalIgnoreCase) ||
        !Path.GetFileName(currentDirectory).StartsWith("Dirvexa-uninstall-", StringComparison.Ordinal))
      throw new InvalidOperationException("The uninstaller must run from its protected temporary workspace.");
  }

  private static void Install(
    ShortcutSelection shortcuts,
    IProgress<InstallProgress> progress,
    CancellationToken cancellationToken)
  {
    cancellationToken.ThrowIfCancellationRequested();
    progress.Report(new(2, "Preparing your private workspace"));
    InstallerPaths.ValidateMutableRoot(InstallerPaths.InstallRoot);
    Directory.CreateDirectory(InstallerPaths.InstallRoot);
    InstallerPaths.ValidateMutableRoot(InstallerPaths.InstallRoot);
    EnsureApplicationIsClosed(InstallerPaths.InstallRoot);

    using var payload = OpenPayload();
    var payloadHash = Convert.ToHexString(SHA256.HashData(payload)).ToLowerInvariant();
    payload.Position = 0;
    var versionDirectory = VersionDirectory(Version);
    InstallPayload(payload, payloadHash, versionDirectory, progress, cancellationToken);

    cancellationToken.ThrowIfCancellationRequested();
    progress.Report(new(86, "Creating the Dirvexa launcher"));
    InstallStableLauncher();

    progress.Report(new(91, "Adding your shortcuts"));
    RemoveLegacyInstallFiles();
    ApplyShortcuts(shortcuts);

    progress.Report(new(96, "Registering Dirvexa with Windows"));
    RegisterUninstall();
    CleanupOldVersionDirectories(versionDirectory);
    RefreshShellIcons();
    progress.Report(new(100, "Installation complete"));
  }

  private static void InstallPayload(
    Stream payload,
    string payloadHash,
    string destination,
    IProgress<InstallProgress> progress,
    CancellationToken cancellationToken)
  {
    var marker = Path.Combine(destination, ".payload-sha256");
    if (Directory.Exists(destination) &&
        (File.GetAttributes(destination) & FileAttributes.ReparsePoint) != 0)
      throw new InvalidOperationException("The version folder is a reparse point and cannot be replaced safely.");
    if (File.Exists(marker) &&
        string.Equals(File.ReadAllText(marker).Trim(), payloadHash, StringComparison.OrdinalIgnoreCase) &&
        File.Exists(Path.Combine(destination, ApplicationExecutable)))
    {
      progress.Report(new(82, "Application files are already installed"));
      return;
    }

    var temporary = Path.GetFullPath(Path.Combine(
      InstallerPaths.InstallRoot,
      $".install-{Guid.NewGuid():N}"));
    InstallerPaths.EnsureChild(InstallerPaths.InstallRoot, temporary);
    Directory.CreateDirectory(temporary);

    try
    {
      using var archive = new ZipArchive(payload, ZipArchiveMode.Read, leaveOpen: true);
      var entry = ValidatePayloadArchive(archive);
      var output = Path.GetFullPath(Path.Combine(temporary, entry.FullName));
      InstallerPaths.EnsureChild(temporary, output);
      var buffer = new byte[128 * 1024];
      long copied = 0;
      using (var source = entry.Open())
      using (var target = new FileStream(
        output,
        FileMode.CreateNew,
        FileAccess.Write,
        FileShare.None,
        buffer.Length,
        FileOptions.SequentialScan))
      {
        while (true)
        {
          cancellationToken.ThrowIfCancellationRequested();
          var read = source.Read(buffer, 0, buffer.Length);
          if (read == 0) break;
          target.Write(buffer, 0, read);
          copied += read;
          var percentage = 8 + (int)Math.Min(72, copied * 72 / Math.Max(1, entry.Length));
          progress.Report(new(percentage, "Installing application files"));
        }
        target.Flush(true);
      }

      File.WriteAllText(Path.Combine(temporary, ".payload-sha256"), payloadHash);
      if (Directory.Exists(destination)) DeleteDirectoryWithRetry(destination);
      Directory.Move(temporary, destination);
      progress.Report(new(82, "Application files installed"));
    }
    finally
    {
      if (Directory.Exists(temporary)) DeleteDirectoryWithRetry(temporary);
    }
  }

  private static void InstallStableLauncher()
  {
    var current = Environment.ProcessPath
      ?? throw new InvalidOperationException("The setup executable path is unavailable.");
    if (InstallerPaths.PathsEqual(current, InstallerPaths.InstalledLauncher)) return;

    var pending = InstallerPaths.InstalledLauncher + ".new";
    File.Copy(current, pending, true);
    using (var stream = new FileStream(pending, FileMode.Open, FileAccess.Read, FileShare.Read))
      _ = SHA256.HashData(stream);
    File.Move(pending, InstallerPaths.InstalledLauncher, true);
  }

  private static void ApplyShortcuts(ShortcutSelection shortcuts)
  {
    ApplyShortcut(InstallerPaths.DesktopShortcut, shortcuts.Desktop);
    ApplyShortcut(InstallerPaths.StartMenuShortcut, shortcuts.StartMenu);
  }

  private static void ApplyShortcut(string shortcutPath, bool requested)
  {
    if (!requested)
    {
      DeleteFileIfExists(shortcutPath);
      return;
    }

    Directory.CreateDirectory(Path.GetDirectoryName(shortcutPath)!);
    var shellType = Type.GetTypeFromProgID("WScript.Shell")
      ?? throw new InvalidOperationException("Windows shortcut services are unavailable.");
    dynamic shell = Activator.CreateInstance(shellType)!;
    dynamic shortcut = shell.CreateShortcut(shortcutPath);
    try
    {
      shortcut.TargetPath = InstallerPaths.InstalledLauncher;
      shortcut.WorkingDirectory = InstallerPaths.InstallRoot;
      shortcut.IconLocation = $"{InstallerPaths.InstalledLauncher},0";
      shortcut.Description = "Private, offline filesystem analysis";
      shortcut.Save();
    }
    finally
    {
      Marshal.FinalReleaseComObject(shortcut);
      Marshal.FinalReleaseComObject(shell);
    }
  }

  private static void RegisterUninstall()
  {
    using (var key = Registry.CurrentUser.CreateSubKey(UninstallRegistryPath, true))
    {
      key.SetValue("DisplayName", "Dirvexa", RegistryValueKind.String);
      key.SetValue("DisplayVersion", Version, RegistryValueKind.String);
      key.SetValue("Publisher", "Fallax Vision", RegistryValueKind.String);
      key.SetValue("DisplayIcon", InstallerPaths.InstalledLauncher, RegistryValueKind.String);
      key.SetValue("InstallLocation", InstallerPaths.InstallRoot, RegistryValueKind.String);
      key.SetValue("UninstallString", $"\"{InstallerPaths.InstalledLauncher}\" --uninstall", RegistryValueKind.String);
      key.SetValue("NoModify", 1, RegistryValueKind.DWord);
      key.SetValue("NoRepair", 1, RegistryValueKind.DWord);
      key.SetValue("EstimatedSize", EstimateInstalledKilobytes(), RegistryValueKind.DWord);
    }

    using var productKey = Registry.CurrentUser.CreateSubKey(ProductRegistryPath, true);
    productKey.SetValue("InstallLocation", InstallerPaths.InstallRoot, RegistryValueKind.String);
  }

  private static int EstimateInstalledKilobytes()
  {
    long bytes = 0;
    var options = new EnumerationOptions
    {
      RecurseSubdirectories = true,
      IgnoreInaccessible = true,
      AttributesToSkip = FileAttributes.ReparsePoint
    };
    foreach (var file in Directory.EnumerateFiles(InstallerPaths.InstallRoot, "*", options))
    {
      try { bytes += new FileInfo(file).Length; }
      catch (IOException) { }
      catch (UnauthorizedAccessException) { }
      if (bytes >= int.MaxValue * 1024L) return int.MaxValue;
    }
    return (int)Math.Max(1, bytes / 1024L);
  }

  private static void RemoveLegacyInstallFiles()
  {
    DeleteFileIfExists(Path.Combine(InstallerPaths.InstallRoot, "Uninstall.exe"));
    if (Directory.Exists(InstallerPaths.LegacyStartMenuFolder))
      DeleteDirectoryWithRetry(InstallerPaths.LegacyStartMenuFolder);
  }

  private static void CleanupOldVersionDirectories(string currentDirectory)
  {
    foreach (var directory in Directory.EnumerateDirectories(InstallerPaths.InstallRoot, "app-v*"))
    {
      if (InstallerPaths.PathsEqual(directory, currentDirectory)) continue;
      try { DeleteDirectoryWithRetry(directory); }
      catch (IOException) { }
      catch (UnauthorizedAccessException) { }
    }
  }

  private static void Uninstall(
    bool deleteData,
    IProgress<InstallProgress> progress,
    CancellationToken cancellationToken)
  {
    cancellationToken.ThrowIfCancellationRequested();
    InstallerPaths.EnsureExact(
      Path.Combine(InstallerPaths.LocalAppData, "Programs", "Dirvexa"),
      InstallerPaths.InstallRoot);
    InstallerPaths.EnsureExact(
      Path.Combine(InstallerPaths.LocalAppData, "Dirvexa"),
      InstallerPaths.DataRoot);
    InstallerPaths.ValidateMutableRoot(InstallerPaths.InstallRoot);
    InstallerPaths.ValidateMutableRoot(InstallerPaths.DataRoot);

    progress.Report(new(8, "Closing Dirvexa"));
    EnsureApplicationIsClosed(InstallerPaths.InstallRoot);

    progress.Report(new(26, "Removing Windows shortcuts"));
    DeleteFileIfExists(InstallerPaths.DesktopShortcut);
    DeleteFileIfExists(InstallerPaths.StartMenuShortcut);
    if (Directory.Exists(InstallerPaths.LegacyStartMenuFolder))
      DeleteDirectoryWithRetry(InstallerPaths.LegacyStartMenuFolder);

    progress.Report(new(44, "Removing Windows registration"));
    Registry.CurrentUser.DeleteSubKeyTree(UninstallRegistryPath, false);
    Registry.CurrentUser.DeleteSubKeyTree(ProductRegistryPath, false);

    progress.Report(new(64, "Removing application files"));
    if (Directory.Exists(InstallerPaths.InstallRoot))
      DeleteDirectoryWithRetry(InstallerPaths.InstallRoot);

    if (deleteData && Directory.Exists(InstallerPaths.DataRoot))
    {
      progress.Report(new(82, "Removing local scan history and settings"));
      DeleteDirectoryWithRetry(InstallerPaths.DataRoot);
    }

    progress.Report(new(100, deleteData
      ? "Dirvexa and its local data were removed"
      : "Dirvexa was removed; local data was preserved"));
  }

  private static void EnsureApplicationIsClosed(string installRoot)
  {
    var currentProcessId = Environment.ProcessId;
    var candidates = Process.GetProcesses()
      .Where(process => process.Id != currentProcessId)
      .Where(process => ProcessBelongsToInstall(process, installRoot))
      .ToArray();

    try
    {
      foreach (var process in candidates)
      {
        try { process.CloseMainWindow(); }
        catch (InvalidOperationException) { }
      }

      var deadline = DateTime.UtcNow.AddSeconds(8);
      foreach (var process in candidates)
      {
        var remaining = deadline - DateTime.UtcNow;
        if (remaining > TimeSpan.Zero)
        {
          try { process.WaitForExit((int)remaining.TotalMilliseconds); }
          catch (InvalidOperationException) { }
        }
      }

      var running = candidates.Where(process => !SafeHasExited(process)).ToArray();
      if (running.Length == 0) return;
      throw new InvalidOperationException("Finish or cancel the scan and close Dirvexa, then try setup again.");
    }
    finally
    {
      foreach (var process in candidates) process.Dispose();
    }
  }

  private static bool ProcessBelongsToInstall(Process process, string installRoot)
  {
    try
    {
      var path = process.MainModule?.FileName;
      return path is not null && InstallerPaths.IsChild(installRoot, path);
    }
    catch (System.ComponentModel.Win32Exception) { return false; }
    catch (InvalidOperationException) { return false; }
    catch (NotSupportedException) { return false; }
  }

  private static bool SafeHasExited(Process process)
  {
    try { return process.HasExited; }
    catch (InvalidOperationException) { return true; }
  }

  public static void ScheduleWorkerCleanup()
  {
    ValidateUninstallWorker();
    var current = Environment.ProcessPath;
    if (current is null) return;
    // A same-user helper waits for this executable's lock to close. Delayed
    // reboot deletion requires privileges unavailable to per-user setup.
    var quotedWorker = current.Replace("'", "''");
    var script = $$"""
      $ErrorActionPreference = 'Stop'
      $workerPath = [IO.Path]::GetFullPath('{{quotedWorker}}')
      $workerDirectory = [IO.Path]::GetDirectoryName($workerPath)
      $tempRoot = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd('\') + '\'
      if (-not $workerDirectory.StartsWith($tempRoot, [StringComparison]::OrdinalIgnoreCase)) { exit 1 }
      if ([IO.Path]::GetFileName($workerDirectory) -notmatch '^Dirvexa-uninstall-[a-f0-9]{32}$') { exit 1 }
      if ([IO.Path]::GetFileName($workerPath) -ne 'Dirvexa.Uninstall.exe') { exit 1 }
      Wait-Process -Id {{Environment.ProcessId}} -Timeout 86400 -ErrorAction SilentlyContinue
      if (Get-Process -Id {{Environment.ProcessId}} -ErrorAction SilentlyContinue) { exit 1 }
      for ($attempt = 0; $attempt -lt 20; $attempt++) {
        try {
          $folder = Get-Item -LiteralPath $workerDirectory -Force
          if ($folder.Attributes -band [IO.FileAttributes]::ReparsePoint) { exit 1 }
          if (Test-Path -LiteralPath $workerPath) { Remove-Item -LiteralPath $workerPath -Force }
          Remove-Item -LiteralPath $workerDirectory -Force
          exit 0
        } catch { Start-Sleep -Milliseconds 500 }
      }
      """;
    var start = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "WindowsPowerShell", "v1.0", "powershell.exe"))
    {
      UseShellExecute = false,
      CreateNoWindow = true,
      WindowStyle = ProcessWindowStyle.Hidden,
      WorkingDirectory = Environment.SystemDirectory
    };
    start.ArgumentList.Add("-NoProfile");
    start.ArgumentList.Add("-NonInteractive");
    start.ArgumentList.Add("-EncodedCommand");
    start.ArgumentList.Add(Convert.ToBase64String(System.Text.Encoding.Unicode.GetBytes(script)));
    Process.Start(start)?.Dispose();
  }

  private static Stream OpenPayload() =>
    Assembly.GetExecutingAssembly().GetManifestResourceStream(PayloadResource)
    ?? throw new InvalidOperationException(
      "This setup does not contain the Dirvexa application payload. Use an official packaged release.");

  private static void ValidatePayload(Stream payload)
  {
    using var archive = new ZipArchive(payload, ZipArchiveMode.Read, leaveOpen: true);
    _ = ValidatePayloadArchive(archive);
  }

  private static ZipArchiveEntry ValidatePayloadArchive(ZipArchive archive)
  {
    if (archive.Entries.Count != 1)
      throw new InvalidDataException("The Dirvexa package contains an unexpected number of files.");
    var entry = archive.Entries[0];
    if (!entry.FullName.Equals(ApplicationExecutable, StringComparison.Ordinal) ||
        entry.Length is <= 0 or > MaximumExpandedPayloadBytes)
      throw new InvalidDataException("The Dirvexa application payload is invalid.");
    return entry;
  }

  private static string VersionDirectory(string version)
  {
    var directory = Path.GetFullPath(Path.Combine(InstallerPaths.InstallRoot, $"app-v{version}"));
    InstallerPaths.EnsureChild(InstallerPaths.InstallRoot, directory);
    InstallerPaths.ValidateMutableRoot(directory);
    return directory;
  }

  private static string ApplicationPath(string version) =>
    Path.Combine(VersionDirectory(version), ApplicationExecutable);

  private static string ReadSafeVersion()
  {
    var raw = Assembly.GetExecutingAssembly()
      .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?
      .InformationalVersion ?? "0.0.0";
    var value = raw.Split('+')[0];
    if (value.Length is < 5 or > 64 ||
        value.Any(character => !(char.IsAsciiLetterOrDigit(character) || character is '.' or '-')))
      throw new InvalidOperationException("The setup version is invalid.");
    return value;
  }

  private static void DeleteFileIfExists(string path)
  {
    if (!File.Exists(path)) return;
    DeleteWithRetry(() => File.Delete(path));
  }

  private static void DeleteDirectoryWithRetry(string directory)
  {
    var fullDirectory = Path.GetFullPath(directory);
    if (!Directory.Exists(fullDirectory)) return;
    var attributes = File.GetAttributes(fullDirectory);
    if ((attributes & FileAttributes.ReparsePoint) != 0)
    {
      DeleteWithRetry(() => Directory.Delete(fullDirectory, false));
      return;
    }

    foreach (var entry in Directory.EnumerateFileSystemEntries(fullDirectory))
    {
      var fullEntry = Path.GetFullPath(entry);
      InstallerPaths.EnsureChild(fullDirectory, fullEntry);
      var entryAttributes = File.GetAttributes(fullEntry);
      if ((entryAttributes & FileAttributes.Directory) != 0)
      {
        if ((entryAttributes & FileAttributes.ReparsePoint) != 0)
          DeleteWithRetry(() => Directory.Delete(fullEntry, false));
        else
          DeleteDirectoryWithRetry(fullEntry);
      }
      else
      {
        DeleteWithRetry(() => File.Delete(fullEntry));
      }
    }
    DeleteWithRetry(() => Directory.Delete(fullDirectory, false));
  }

  private static void DeleteWithRetry(Action delete)
  {
    for (var attempt = 0; ; attempt++)
    {
      try
      {
        delete();
        return;
      }
      catch (Exception exception) when (
        attempt < 5 && exception is IOException or UnauthorizedAccessException)
      {
        Thread.Sleep(250);
      }
    }
  }

  [DllImport("shell32.dll")]
  private static extern void SHChangeNotify(uint eventId, uint flags, nint item1, nint item2);

  private static void RefreshShellIcons() => SHChangeNotify(0x08000000, 0, 0, 0);

}
