using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using Dirvexa.Core;

namespace Dirvexa.App.ViewModels;

public sealed partial class FilterEditor : ObservableObject
{
  [ObservableProperty] private string _minimum = "";
  [ObservableProperty] private string _maximum = "";
  [ObservableProperty] private string _from = "";
  [ObservableProperty] private string _through = "";
  [ObservableProperty] private string _extension = "";
  [ObservableProperty] private string _pathText = "";
  [ObservableProperty] private string _error = "";

  public void Load(FileFilters? filters)
  {
    Minimum = filters?.MinBytes?.ToString(CultureInfo.InvariantCulture) ?? "";
    Maximum = filters?.MaxBytes?.ToString(CultureInfo.InvariantCulture) ?? "";
    From = filters?.ModifiedFrom?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) ?? "";
    Through = filters?.ModifiedThrough?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) ?? "";
    Extension = filters?.Extension == "" ? "." : filters?.Extension ?? "";
    PathText = filters?.PathContains ?? "";
    Error = "";
  }

  public bool TryApply(out FileFilters? filters)
  {
    filters = null;
    if (!TrySize(Minimum, out var min) || !TrySize(Maximum, out var max) || min > max)
      Error = "Enter valid sizes with the minimum no greater than the maximum.";
    else if (!TryDate(From, out var from) || !TryDate(Through, out var through) || from > through)
      Error = "Use YYYY-MM-DD dates in chronological order.";
    else
    {
      var ext = Extension.Trim();
      string? suffix = ext switch
      {
        "" => null,
        "." => "",
        _ => ext.StartsWith('.') ? ext : "." + ext
      };
      var values = new FileFilters(min, max, from, through, suffix,
        string.IsNullOrWhiteSpace(PathText) ? null : PathText.Trim());
      filters = values == new FileFilters() ? null : values;
      Error = "";
      return true;
    }
    return false;
  }

  private static bool TrySize(string text, out long? bytes)
  {
    bytes = null;
    text = text.Trim().ToUpperInvariant();
    if (text.Length == 0) return true;
    string[] units = ["KB", "MB", "GB", "TB", "B"];
    var index = Array.FindIndex(units, unit => text.EndsWith(unit, StringComparison.Ordinal));
    if (index >= 0) text = text[..^units[index].Length].TrimEnd();
    long factor = index is < 0 or 4 ? 1 : 1L << ((index + 1) * 10);
    if (!decimal.TryParse(text, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var size)
        || size > (decimal)long.MaxValue / factor) return false;
    var value = size * factor;
    if (value != decimal.Truncate(value) || value > long.MaxValue) return false;
    bytes = (long)value;
    return true;
  }

  private static bool TryDate(string text, out DateOnly? date)
  {
    date = null;
    if (string.IsNullOrWhiteSpace(text)) return true;
    if (!DateOnly.TryParseExact(text.Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var value)
        || value.Year is 1 or 9999) return false;
    date = value;
    return true;
  }
}
