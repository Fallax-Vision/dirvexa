using Avalonia;
using Avalonia.Controls;
using Dirvexa.App.ViewModels;

namespace Dirvexa.App.Views;

public sealed class TreemapPanel : Panel
{
  protected override Size MeasureOverride(Size availableSize)
  {
    foreach (var child in Children) child.Measure(availableSize);
    return default;
  }

  protected override Size ArrangeOverride(Size finalSize)
  {
    if (Children.Count == 0) return finalSize;
    var weights = Children.Select(child => child.DataContext is MapTile tile ? (double)tile.Item.Bytes : 1).ToArray();
    Split(0, weights.Length, new Rect(finalSize));
    return finalSize;

    // Bisect on the longer side near half the bytes, reserving space for small targets.
    void Split(int start, int end, Rect bounds)
    {
      if (end - start == 1)
      {
        Children[start].Measure(bounds.Size);
        Children[start].Arrange(bounds);
        return;
      }
      double total = 0;
      for (var i = start; i < end; i++) total += weights[i];
      const int width = 100, height = 40;
      var columns = Math.Max(1, (int)(bounds.Width / width));
      var rows = Math.Max(1, (int)(bounds.Height / height));
      var horizontal = columns >= rows;
      var length = horizontal ? bounds.Width : bounds.Height;
      var step = horizontal ? width : height;
      var lanes = horizontal ? rows : columns;
      var pivot = start + 1;
      var cut = length / 2;
      var best = double.MaxValue;
      double left = 0;
      for (var i = start + 1; i < end; i++)
      {
        left += weights[i - 1];
        var min = Math.Ceiling((i - start) / (double)lanes) * step;
        var max = length - Math.Ceiling((end - i) / (double)lanes) * step;
        var distance = Math.Abs(left / total - 0.5);
        if (min > max || distance >= best) continue;
        best = distance;
        pivot = i;
        cut = Math.Clamp(length * left / total, min, max);
      }
      if (horizontal)
      {
        Split(start, pivot, new Rect(bounds.X, bounds.Y, cut, bounds.Height));
        Split(pivot, end, new Rect(bounds.X + cut, bounds.Y, length - cut, bounds.Height));
      }
      else
      {
        Split(start, pivot, new Rect(bounds.X, bounds.Y, bounds.Width, cut));
        Split(pivot, end, new Rect(bounds.X, bounds.Y + cut, bounds.Width, length - cut));
      }
    }
  }
}
