using Dirvexa.Core;

namespace Dirvexa.App.Infrastructure;

internal static class LocalExport
{
  public static Task<T> WriteAsync<T>(string path, string extension, Func<Stream, Task<T>> write, CancellationToken token) =>
    Task.Run(async () =>
    {
      var directory = Path.GetDirectoryName(path);
      if (directory is null || !Path.IsPathFullyQualified(path) ||
          !string.Equals(Path.GetExtension(path), extension, StringComparison.OrdinalIgnoreCase) ||
          Path.GetFileName(path).IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 ||
          !string.Equals(PathValidator.ValidateLocalDirectory(directory).NormalizedPath,
            Path.TrimEndingDirectorySeparator(directory), StringComparison.OrdinalIgnoreCase))
        throw new ArgumentException($"Choose a local folder and a {extension} filename.");

      if (File.Exists(path)) throw new ArgumentException("Choose a new filename. Existing files are never replaced.");
      var temporary = Path.Combine(directory, $".dirvexa-{Guid.NewGuid():N}.tmp");
      T result;
      var created = false;
      try
      {
        using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
        {
          created = true;
          result = await write(stream);
        }
        token.ThrowIfCancellationRequested();
        File.Move(temporary, path);
        created = false;
        return result;
      }
      finally
      {
        if (created) File.Delete(temporary);
      }
    }, token);
}
