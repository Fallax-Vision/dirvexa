namespace Dirvexa.App.Infrastructure;

public sealed class AppPaths
{
  public AppPaths(string? root = null)
  {
    Root = Path.GetFullPath(root ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Dirvexa"));
    Data = Path.Combine(Root, "data");
    Logs = Path.Combine(Root, "logs");
    Database = Path.Combine(Data, "dirvexa.db");
    Settings = Path.Combine(Root, "settings.json");

    ValidateOwnedPaths();
    Directory.CreateDirectory(Root);
    Directory.CreateDirectory(Data);
    Directory.CreateDirectory(Logs);
  }

  public string Root { get; }
  public string Data { get; }
  public string Logs { get; }
  public string Database { get; }
  public string Settings { get; }

  public void ValidateOwnedPaths()
  {
    foreach (var target in new[] { Root, Data, Logs, Database, Settings })
    {
      var current = target;
      while (!string.IsNullOrEmpty(current))
      {
        if ((File.Exists(current) || Directory.Exists(current)) &&
            (File.GetAttributes(current) & FileAttributes.ReparsePoint) != 0)
          throw new IOException("Dirvexa data cannot be stored through a reparse point.");
        current = Path.GetDirectoryName(current);
      }
    }
  }
}
