using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;
using System.ComponentModel;
using Avalonia.Interactivity;
using Dirvexa.App.ViewModels;

namespace Dirvexa.App.Views;

public partial class MainWindow : Window
{
  private bool _allowClose;
  private bool _wasNarrow;

  private MainWindowViewModel? _observedViewModel;
  private IInputElement? _previousFocus;
  private bool _closePending;

  public MainWindow()
  {
    InitializeComponent();
    DataContextChanged += (_, _) =>
    {
      if (_observedViewModel is not null) _observedViewModel.PropertyChanged -= OnViewModelChanged;
      _observedViewModel = DataContext as MainWindowViewModel;
      if (_observedViewModel is not null) _observedViewModel.PropertyChanged += OnViewModelChanged;
    };
    KeyDown += (_, args) =>
    {
      if (args.Key == Key.Escape && _observedViewModel?.IsDialogOpen == true)
      {
        args.Handled = true;
        _observedViewModel.ChooseDialogCancelCommand.Execute(null);
      }
    };
  }

  private void OnViewModelChanged(object? sender, PropertyChangedEventArgs args)
  {
    if (args.PropertyName != nameof(MainWindowViewModel.IsDialogOpen)) return;
    if (_observedViewModel?.IsDialogOpen == true)
    {
      _previousFocus = FocusManager?.GetFocusedElement();
      Dispatcher.UIThread.Post(() => DialogCancelButton.Focus());
    }
    else Dispatcher.UIThread.Post(() => _previousFocus?.Focus());
  }

  private void OnMinimizeClick(object? sender, RoutedEventArgs eventArgs) =>
    WindowState = WindowState.Minimized;

  private void OnMaximizeClick(object? sender, RoutedEventArgs eventArgs) =>
    WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;

  private void OnCloseClick(object? sender, RoutedEventArgs eventArgs) => Close();

  private async void OnClosing(object? sender, WindowClosingEventArgs eventArgs)
  {
    if (_allowClose || DataContext is not MainWindowViewModel viewModel || (!viewModel.IsScanRunning && !viewModel.Results.IsExporting)) return;
    eventArgs.Cancel = true;
    if (_closePending) return;
    _closePending = true;
    try
    {
      if (!await viewModel.HandleCloseRequestAsync()) return;
      _allowClose = true;
      Close();
    }
    finally { _closePending = false; }
  }

  private void OnSizeChanged(object? sender, SizeChangedEventArgs eventArgs)
  {
    if (DataContext is not MainWindowViewModel viewModel) return;
    var isNarrow = eventArgs.NewSize.Width < 1050;
    if (isNarrow && !_wasNarrow) viewModel.Results.IsTreeVisible = false;
    if (!isNarrow && _wasNarrow) viewModel.Results.IsTreeVisible = true;
    _wasNarrow = isNarrow;
  }
}
