using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace Dirvexa.Setup;

internal sealed class InstallerForm : Form
{
  private readonly InstallerMode _mode;
  private readonly InstallerPalette _palette = InstallerPalette.FromSystem();
  private readonly Label _heading;
  private readonly Label _description;
  private readonly Label _locationValue;
  private readonly ModernCheckBox _desktopShortcut;
  private readonly ModernCheckBox _startMenuShortcut;
  private readonly ModernCheckBox _deleteData;
  private readonly Label _status;
  private readonly ModernProgressBar _progress;
  private readonly ModernButton _primaryButton;
  private readonly ModernButton _secondaryButton;
  private readonly ModernButton _closeButton;
  private readonly RoundedPanel _locationPanel;
  private readonly RoundedPanel _dataPanel;
  private readonly FlowLayoutPanel _readyPanel;
  private readonly TableLayoutPanel _progressPanel;
  private readonly FlowLayoutPanel _footerActions;
  private readonly Label _privacy;
  private InstallerViewState _state = InstallerViewState.Ready;

  public InstallerForm(InstallerMode mode)
  {
    _mode = mode;
    Text = mode == InstallerMode.Uninstall ? "Uninstall Dirvexa" : "Install Dirvexa";
    FormBorderStyle = FormBorderStyle.None;
    AutoScaleDimensions = new SizeF(96f, 96f);
    AutoScaleMode = AutoScaleMode.Dpi;
    ClientSize = new Size(640, 500);
    StartPosition = FormStartPosition.CenterScreen;
    BackColor = _palette.Window;
    ForeColor = _palette.Text;
    DoubleBuffered = true;
    KeyPreview = true;
    AccessibleName = Text;
    Padding = new Padding(1);

    try { Icon = Icon.ExtractAssociatedIcon(Environment.ProcessPath!); }
    catch { }

    var rootLayout = new TableLayoutPanel
    {
      Dock = DockStyle.Fill,
      BackColor = _palette.Window,
      Margin = Padding.Empty,
      Padding = Padding.Empty,
      ColumnCount = 1,
      RowCount = 2
    };
    rootLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
    rootLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 58f));
    rootLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));

    var titleBar = new TableLayoutPanel
    {
      Dock = DockStyle.Fill,
      BackColor = _palette.Window,
      Margin = Padding.Empty,
      Padding = new Padding(16, 9, 12, 9),
      ColumnCount = 5,
      RowCount = 1
    };
    titleBar.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 28f));
    titleBar.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 12f));
    titleBar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
    titleBar.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 42f));
    titleBar.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 42f));
    titleBar.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
    titleBar.MouseDown += TitleBar_MouseDown;

    var icon = new PictureBox
    {
      Dock = DockStyle.Fill,
      Margin = Padding.Empty,
      SizeMode = PictureBoxSizeMode.Zoom,
      BackColor = Color.Transparent,
      Image = Icon?.ToBitmap()
    };
    icon.MouseDown += TitleBar_MouseDown;

    var titleStack = new TableLayoutPanel
    {
      Dock = DockStyle.Fill,
      BackColor = Color.Transparent,
      Margin = Padding.Empty,
      Padding = Padding.Empty,
      ColumnCount = 1,
      RowCount = 2
    };
    titleStack.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
    titleStack.RowStyles.Add(new RowStyle(SizeType.Percent, 58f));
    titleStack.RowStyles.Add(new RowStyle(SizeType.Percent, 42f));
    var title = CreateLabel(
      mode == InstallerMode.Uninstall ? "Dirvexa Uninstaller" : "Dirvexa Setup",
      11.5f,
      FontStyle.Bold,
      _palette.Text);
    title.Dock = DockStyle.Fill;
    title.Margin = Padding.Empty;
    title.TextAlign = ContentAlignment.BottomLeft;
    title.MouseDown += TitleBar_MouseDown;

    var version = CreateLabel($"Version {InstallerEngine.Version} · {InstallerEngine.Architecture}", 8.25f, FontStyle.Regular, _palette.Muted);
    version.Dock = DockStyle.Fill;
    version.Margin = Padding.Empty;
    version.TextAlign = ContentAlignment.TopLeft;
    version.MouseDown += TitleBar_MouseDown;
    titleStack.Controls.Add(title, 0, 0);
    titleStack.Controls.Add(version, 0, 1);

    var minimize = new ModernButton(_palette, ButtonTone.Ghost)
    {
      Text = "—",
      Dock = DockStyle.Fill,
      Margin = new Padding(4, 0, 2, 0),
      AccessibleName = "Minimize setup"
    };
    minimize.Click += (_, _) => WindowState = FormWindowState.Minimized;
    _closeButton = new ModernButton(_palette, ButtonTone.Ghost)
    {
      Text = "×",
      Dock = DockStyle.Fill,
      Margin = new Padding(4, 0, 0, 0),
      AccessibleName = "Close setup"
    };
    _closeButton.Click += (_, _) => Close();
    titleBar.Controls.Add(icon, 0, 0);
    titleBar.Controls.Add(titleStack, 2, 0);
    titleBar.Controls.Add(minimize, 3, 0);
    titleBar.Controls.Add(_closeButton, 4, 0);

    var contentHost = new Panel
    {
      Dock = DockStyle.Fill,
      BackColor = _palette.Window,
      Margin = Padding.Empty,
      Padding = new Padding(24, 12, 24, 24)
    };
    var card = new RoundedPanel(_palette.Surface, _palette.Border, 16)
    {
      Dock = DockStyle.Fill,
      Margin = Padding.Empty,
      Padding = new Padding(32, 26, 32, 22)
    };
    var cardLayout = new TableLayoutPanel
    {
      Dock = DockStyle.Fill,
      BackColor = _palette.Surface,
      Margin = Padding.Empty,
      Padding = Padding.Empty,
      ColumnCount = 1,
      RowCount = 4
    };
    cardLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
    cardLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 80f));
    cardLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
    cardLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 48f));
    cardLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 28f));

    var headerLayout = new TableLayoutPanel
    {
      Dock = DockStyle.Fill,
      BackColor = _palette.Surface,
      Margin = Padding.Empty,
      Padding = Padding.Empty,
      ColumnCount = 1,
      RowCount = 2
    };
    headerLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
    headerLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 39f));
    headerLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));

    _heading = CreateLabel(string.Empty, 20f, FontStyle.Bold, _palette.Text);
    _heading.Dock = DockStyle.Fill;
    _heading.Margin = Padding.Empty;
    _heading.TextAlign = ContentAlignment.BottomLeft;

    _description = CreateLabel(string.Empty, 10f, FontStyle.Regular, _palette.Muted);
    _description.Dock = DockStyle.Fill;
    _description.Margin = Padding.Empty;
    _description.Padding = new Padding(1, 2, 0, 0);
    _description.TextAlign = ContentAlignment.TopLeft;
    headerLayout.Controls.Add(_heading, 0, 0);
    headerLayout.Controls.Add(_description, 0, 1);

    _readyPanel = new FlowLayoutPanel
    {
      Dock = DockStyle.Fill,
      BackColor = _palette.Surface,
      Margin = Padding.Empty,
      Padding = new Padding(0, 18, 0, 12),
      FlowDirection = FlowDirection.TopDown,
      WrapContents = false,
      AutoScroll = true,
      AccessibleName = "Setup options"
    };

    _locationPanel = new RoundedPanel(_palette.Raised, _palette.Border, 10)
    {
      Name = "LocationPanel",
      Height = 64,
      Margin = new Padding(0, 0, 0, 16),
      Padding = new Padding(16, 9, 16, 8),
      AccessibleName = "Install location"
    };
    var locationLayout = new TableLayoutPanel
    {
      Dock = DockStyle.Fill,
      BackColor = _palette.Raised,
      Margin = Padding.Empty,
      Padding = Padding.Empty,
      ColumnCount = 1,
      RowCount = 2
    };
    locationLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
    locationLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 20f));
    locationLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
    var locationTitle = CreateLabel("INSTALL LOCATION", 8f, FontStyle.Bold, _palette.Muted);
    locationTitle.Dock = DockStyle.Fill;
    locationTitle.Margin = Padding.Empty;
    locationTitle.TextAlign = ContentAlignment.MiddleLeft;
    _locationValue = CreateLabel(InstallerPaths.InstallRoot, 9f, FontStyle.Regular, _palette.Text);
    _locationValue.Dock = DockStyle.Fill;
    _locationValue.Margin = Padding.Empty;
    _locationValue.TextAlign = ContentAlignment.MiddleLeft;
    _locationValue.AutoEllipsis = true;
    locationLayout.Controls.Add(locationTitle, 0, 0);
    locationLayout.Controls.Add(_locationValue, 0, 1);
    _locationPanel.Controls.Add(locationLayout);

    _desktopShortcut = new ModernCheckBox(_palette)
    {
      Text = "Create a Desktop shortcut",
      Height = 40,
      Margin = new Padding(0, 0, 0, 4),
      Checked = !File.Exists(InstallerPaths.InstalledLauncher) || File.Exists(InstallerPaths.DesktopShortcut),
      AccessibleName = "Create a Desktop shortcut"
    };
    _startMenuShortcut = new ModernCheckBox(_palette)
    {
      Text = "Create a Start Menu shortcut",
      Height = 40,
      Margin = new Padding(0, 0, 0, 4),
      Checked = !File.Exists(InstallerPaths.InstalledLauncher) ||
        File.Exists(InstallerPaths.StartMenuShortcut) ||
        File.Exists(InstallerPaths.LegacyStartMenuShortcut),
      AccessibleName = "Create a Start Menu shortcut"
    };
    _deleteData = new ModernCheckBox(_palette)
    {
      Text = "Delete scan history, settings, and logs",
      Dock = DockStyle.Fill,
      Margin = Padding.Empty,
      Checked = false,
      AccessibleName = "Delete local Dirvexa data"
    };
    _dataPanel = new RoundedPanel(_palette.Raised, _palette.Border, 10)
    {
      Height = 112,
      Margin = Padding.Empty,
      Padding = new Padding(16, 9, 16, 8),
      Visible = false,
      AccessibleName = "Local data removal options"
    };
    var dataLayout = new TableLayoutPanel
    {
      Dock = DockStyle.Fill,
      BackColor = _palette.Raised,
      Margin = Padding.Empty,
      Padding = Padding.Empty,
      ColumnCount = 1,
      RowCount = 3
    };
    dataLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
    dataLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 20f));
    dataLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
    dataLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 44f));
    var dataTitle = CreateLabel("LOCAL DATA", 8f, FontStyle.Bold, _palette.Muted);
    dataTitle.Dock = DockStyle.Fill;
    dataTitle.Margin = Padding.Empty;
    dataTitle.TextAlign = ContentAlignment.MiddleLeft;
    var dataDescription = CreateLabel(
      "Your data is preserved by default so it is available if you reinstall Dirvexa.",
      8.75f,
      FontStyle.Regular,
      _palette.Muted);
    dataDescription.Dock = DockStyle.Fill;
    dataDescription.Margin = Padding.Empty;
    dataDescription.Padding = new Padding(0, 2, 0, 0);
    dataDescription.TextAlign = ContentAlignment.TopLeft;
    dataLayout.Controls.Add(dataTitle, 0, 0);
    dataLayout.Controls.Add(dataDescription, 0, 1);
    dataLayout.Controls.Add(_deleteData, 0, 2);
    _dataPanel.Controls.Add(dataLayout);
    _readyPanel.Controls.AddRange([_locationPanel, _desktopShortcut, _startMenuShortcut, _dataPanel]);
    _readyPanel.Layout += (_, _) => ResizeReadyControls();

    _progressPanel = new TableLayoutPanel
    {
      Dock = DockStyle.Fill,
      BackColor = _palette.Surface,
      Margin = Padding.Empty,
      Padding = Padding.Empty,
      ColumnCount = 1,
      RowCount = 4,
      Visible = false,
      AccessibleName = "Setup status"
    };
    _progressPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
    _progressPanel.RowStyles.Add(new RowStyle(SizeType.Percent, 50f));
    _progressPanel.RowStyles.Add(new RowStyle(SizeType.Absolute, 56f));
    _progressPanel.RowStyles.Add(new RowStyle(SizeType.Absolute, 16f));
    _progressPanel.RowStyles.Add(new RowStyle(SizeType.Percent, 50f));

    _status = CreateLabel(string.Empty, 9.25f, FontStyle.Regular, _palette.Muted);
    _status.Dock = DockStyle.Fill;
    _status.Margin = Padding.Empty;
    _status.Padding = new Padding(0, 0, 0, 8);
    _status.TextAlign = ContentAlignment.BottomLeft;
    _progress = new ModernProgressBar(_palette)
    {
      Dock = DockStyle.Fill,
      Margin = new Padding(0, 2, 0, 2),
      AccessibleName = "Installation progress"
    };
    _progressPanel.Controls.Add(_status, 0, 1);
    _progressPanel.Controls.Add(_progress, 0, 2);

    _secondaryButton = new ModernButton(_palette, ButtonTone.Secondary)
    {
      Text = "Cancel",
      Size = new Size(104, 42),
      Margin = new Padding(0, 0, 10, 0),
      AccessibleName = "Cancel"
    };
    _secondaryButton.Click += (_, _) => Close();
    _primaryButton = new ModernButton(_palette, ButtonTone.Accent)
    {
      Text = "Install",
      Size = new Size(112, 42),
      Margin = Padding.Empty,
      AccessibleName = "Install Dirvexa"
    };
    _primaryButton.Click += PrimaryButton_Click;

    _footerActions = new FlowLayoutPanel
    {
      Dock = DockStyle.Fill,
      BackColor = _palette.Surface,
      Margin = Padding.Empty,
      Padding = new Padding(0, 3, 0, 3),
      FlowDirection = FlowDirection.RightToLeft,
      WrapContents = false
    };
    _footerActions.Controls.AddRange([_primaryButton, _secondaryButton]);

    _privacy = CreateLabel("Per-user install · No administrator access · Data stays on this device", 8.25f, FontStyle.Regular, _palette.Subtle);
    _privacy.Dock = DockStyle.Fill;
    _privacy.Margin = Padding.Empty;
    _privacy.TextAlign = ContentAlignment.MiddleLeft;

    cardLayout.Controls.Add(headerLayout, 0, 0);
    cardLayout.Controls.Add(_readyPanel, 0, 1);
    cardLayout.Controls.Add(_progressPanel, 0, 1);
    cardLayout.Controls.Add(_footerActions, 0, 2);
    cardLayout.Controls.Add(_privacy, 0, 3);
    card.Controls.Add(cardLayout);
    contentHost.Controls.Add(card);
    rootLayout.Controls.Add(titleBar, 0, 0);
    rootLayout.Controls.Add(contentHost, 0, 1);
    Controls.Add(rootLayout);

    ConfigureReadyState();
    FormClosing += InstallerForm_FormClosing;
    Shown += (_, _) => _primaryButton.Focus();
    AcceptButton = _primaryButton;
    CancelButton = _secondaryButton;
  }

  public bool Succeeded { get; private set; }
  public bool Failed { get; private set; }

  protected override void OnPaint(PaintEventArgs e)
  {
    base.OnPaint(e);
    e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
    using var path = RoundedGeometry.Create(ClientRectangle, 14);
    var previousRegion = Region;
    Region = new Region(path);
    previousRegion?.Dispose();
    using var pen = new Pen(_palette.Border);
    e.Graphics.DrawPath(pen, path);
  }

  private void ConfigureReadyState()
  {
    var uninstalling = _mode == InstallerMode.Uninstall;
    _readyPanel.Visible = true;
    _progressPanel.Visible = false;
    _footerActions.Visible = true;
    _heading.Text = uninstalling
      ? "Uninstall Dirvexa"
      : _mode == InstallerMode.Update ? "Update Dirvexa" : "Install Dirvexa";
    _description.Text = uninstalling
      ? "Remove the application from this account. Your scan history and settings stay safe unless you choose otherwise."
      : "Private, offline storage analysis in one compact Windows app. Setup takes only a moment.";
    _locationPanel.Visible = !uninstalling;
    _desktopShortcut.Visible = !uninstalling;
    _startMenuShortcut.Visible = !uninstalling;
    _dataPanel.Visible = uninstalling;
    _primaryButton.Text = uninstalling
      ? "Uninstall"
      : _mode == InstallerMode.Update ? "Update" : "Install";
    _primaryButton.Tone = uninstalling ? ButtonTone.Destructive : ButtonTone.Accent;
    _primaryButton.Size = new Size(112, 42);
    _secondaryButton.Size = new Size(104, 42);
    _secondaryButton.Text = "Cancel";
    _secondaryButton.AccessibleName = "Cancel";
    _secondaryButton.Visible = true;
    _primaryButton.AccessibleName = _primaryButton.Text + " Dirvexa";
    ResizeReadyControls();
  }

  private async void PrimaryButton_Click(object? sender, EventArgs e)
  {
    if (_state == InstallerViewState.Completed)
    {
      if (_mode != InstallerMode.Uninstall)
      {
        try
        {
          _primaryButton.Enabled = false;
          await Task.Run(InstallerEngine.LaunchInstalledApplication);
        }
        catch (Exception exception)
        {
          _primaryButton.Enabled = true;
          ModernMessageDialog.ShowError("Dirvexa could not open", exception.Message, this);
          return;
        }
      }
      Close();
      return;
    }

    if (_state == InstallerViewState.Running) return;
    await RunOperationAsync();
  }

  private async Task RunOperationAsync()
  {
    SetRunningState();
    var progress = new Progress<InstallProgress>(update =>
    {
      _progress.Value = update.Percentage;
      _status.Text = update.Status;
    });

    try
    {
      if (_mode == InstallerMode.Uninstall)
      {
        await InstallerEngine.UninstallAsync(
          _deleteData.Checked,
          progress,
          CancellationToken.None);
      }
      else
      {
        await InstallerEngine.InstallAsync(
          new(_desktopShortcut.Checked, _startMenuShortcut.Checked),
          progress,
          CancellationToken.None);
      }
      SetCompletedState();
    }
    catch (Exception exception)
    {
      SetFailedState(exception.Message);
    }
  }

  private void SetRunningState()
  {
    _state = InstallerViewState.Running;
    Failed = false;
    _closeButton.Enabled = false;
    _desktopShortcut.Enabled = false;
    _startMenuShortcut.Enabled = false;
    _deleteData.Enabled = false;
    _primaryButton.Enabled = false;
    _secondaryButton.Enabled = false;
    _readyPanel.Visible = false;
    _progressPanel.Visible = true;
    _footerActions.Visible = false;
    _status.Visible = true;
    _status.ForeColor = _palette.Muted;
    _status.Padding = new Padding(0, 0, 0, 8);
    _status.TextAlign = ContentAlignment.BottomLeft;
    _progress.Visible = true;
    _progress.Value = 1;
    _status.Text = _mode == InstallerMode.Uninstall ? "Preparing to uninstall" : "Preparing to install";
    _heading.Text = _mode == InstallerMode.Uninstall
      ? "Removing Dirvexa"
      : _mode == InstallerMode.Update ? "Updating Dirvexa" : "Installing Dirvexa";
    _description.Text = _mode == InstallerMode.Uninstall
      ? "Keep this window open while Dirvexa removes its per-user application files."
      : "Keep this window open while Dirvexa securely updates its per-user application files.";
  }

  private void SetCompletedState()
  {
    _state = InstallerViewState.Completed;
    Succeeded = true;
    Failed = false;
    _closeButton.Enabled = true;
    _primaryButton.Enabled = true;
    _secondaryButton.Enabled = true;
    _readyPanel.Visible = false;
    _progressPanel.Visible = true;
    _footerActions.Visible = true;
    _status.Visible = true;
    _status.ForeColor = _palette.Muted;
    _status.Padding = new Padding(0, 0, 0, 8);
    _status.TextAlign = ContentAlignment.BottomLeft;
    _status.Text = _mode == InstallerMode.Uninstall
      ? (_deleteData.Checked ? "Application and local data removed" : "Application removed; local data preserved")
      : "Installation complete";
    _progress.Visible = true;
    _progress.Value = 100;
    _desktopShortcut.Visible = false;
    _startMenuShortcut.Visible = false;
    _dataPanel.Visible = false;
    _locationPanel.Visible = false;

    if (_mode == InstallerMode.Uninstall)
    {
      _heading.Text = "Dirvexa was removed";
      _description.Text = _deleteData.Checked
        ? "The application and its local scan data have been removed from this account."
        : "The application was removed. Your scan history and settings remain available for a future installation.";
      _primaryButton.Text = "Close";
      _primaryButton.Tone = ButtonTone.Secondary;
      _primaryButton.Size = new Size(104, 42);
      _secondaryButton.Visible = false;
    }
    else
    {
      _heading.Text = "Dirvexa is ready";
      _description.Text = "Installation completed successfully. Open Dirvexa to start analyzing local storage.";
      _primaryButton.Text = "Open Dirvexa";
      _primaryButton.Tone = ButtonTone.Accent;
      _primaryButton.Size = new Size(136, 42);
      _secondaryButton.Text = "Close";
      _secondaryButton.Size = new Size(104, 42);
      _secondaryButton.Visible = true;
      _secondaryButton.AccessibleName = "Close";
    }
    _primaryButton.AccessibleName = _primaryButton.Text;
    _primaryButton.Focus();
  }

  private void SetFailedState(string message)
  {
    _state = InstallerViewState.Failed;
    Failed = true;
    _closeButton.Enabled = true;
    _primaryButton.Enabled = true;
    _secondaryButton.Enabled = true;
    _readyPanel.Visible = false;
    _progressPanel.Visible = true;
    _footerActions.Visible = true;
    _secondaryButton.Visible = true;
    _status.Visible = true;
    _progress.Visible = false;
    _status.ForeColor = _palette.DangerText;
    _status.Padding = Padding.Empty;
    _status.TextAlign = ContentAlignment.MiddleLeft;
    _status.Text = message;
    _heading.Text = _mode == InstallerMode.Uninstall
      ? "Dirvexa could not be removed"
      : "Dirvexa could not be installed";
    _description.Text = "Correct the issue, then try again. No files outside Dirvexa were changed.";
    _primaryButton.Text = "Try again";
    _primaryButton.Tone = _mode == InstallerMode.Uninstall ? ButtonTone.Destructive : ButtonTone.Accent;
    _primaryButton.Size = new Size(112, 42);
    _primaryButton.AccessibleName = _mode == InstallerMode.Uninstall
      ? "Try uninstalling Dirvexa again"
      : "Try installing Dirvexa again";
    _primaryButton.Enabled = true;
    _secondaryButton.Text = "Close";
    _secondaryButton.AccessibleName = "Close";
  }

  private void ResizeReadyControls()
  {
    var availableWidth = Math.Max(0, _readyPanel.ClientSize.Width - _readyPanel.Padding.Horizontal);
    foreach (Control control in _readyPanel.Controls)
    {
      var targetWidth = Math.Max(0, availableWidth - control.Margin.Horizontal);
      if (control.Width != targetWidth) control.Width = targetWidth;
    }
  }

  private void InstallerForm_FormClosing(object? sender, FormClosingEventArgs e)
  {
    if (_state == InstallerViewState.Running) e.Cancel = true;
  }

  private static Label CreateLabel(string text, float size, FontStyle style, Color color) => new()
  {
    Text = text,
    Font = new Font("Segoe UI", size, style, GraphicsUnit.Point),
    ForeColor = color,
    BackColor = Color.Transparent,
    AutoSize = false,
    UseMnemonic = false
  };

  private void TitleBar_MouseDown(object? sender, MouseEventArgs e)
  {
    if (e.Button != MouseButtons.Left) return;
    ReleaseCapture();
    SendMessage(Handle, 0xA1, 0x2, 0);
  }

  [DllImport("user32.dll")]
  private static extern bool ReleaseCapture();

  [DllImport("user32.dll")]
  private static extern nint SendMessage(nint window, int message, int parameter, int value);

  private enum InstallerViewState
  {
    Ready,
    Running,
    Completed,
    Failed
  }
}

internal readonly record struct InstallerPalette(
  Color Window,
  Color Surface,
  Color Raised,
  Color Border,
  Color Text,
  Color Muted,
  Color Subtle,
  Color Accent,
  Color AccentHover,
  Color AccentText,
  Color Secondary,
  Color SecondaryHover,
  Color Danger,
  Color DangerHover,
  Color DangerText)
{
  public static InstallerPalette FromSystem()
  {
    if (SystemInformation.HighContrast)
    {
      return new(
        SystemColors.Window,
        SystemColors.Control,
        SystemColors.ControlLight,
        SystemColors.ControlDark,
        SystemColors.ControlText,
        SystemColors.GrayText,
        SystemColors.GrayText,
        SystemColors.Highlight,
        SystemColors.HotTrack,
        SystemColors.HighlightText,
        SystemColors.ControlLight,
        SystemColors.ControlDark,
        SystemColors.Highlight,
        SystemColors.HotTrack,
        SystemColors.ControlText);
    }

    return IsLightTheme()
      ? new(
        Color.FromArgb(245, 247, 246),
        Color.FromArgb(255, 255, 255),
        Color.FromArgb(246, 248, 247),
        Color.FromArgb(215, 221, 218),
        Color.FromArgb(25, 30, 28),
        Color.FromArgb(92, 103, 98),
        Color.FromArgb(121, 130, 126),
        Color.FromArgb(23, 197, 85),
        Color.FromArgb(20, 174, 75),
        Color.FromArgb(7, 28, 14),
        Color.FromArgb(230, 234, 232),
        Color.FromArgb(216, 222, 219),
        Color.FromArgb(183, 50, 57),
        Color.FromArgb(158, 40, 46),
        Color.FromArgb(168, 39, 45))
      : new(
        Color.FromArgb(7, 9, 8),
        Color.FromArgb(16, 19, 18),
        Color.FromArgb(27, 31, 29),
        Color.FromArgb(45, 51, 48),
        Color.FromArgb(241, 244, 242),
        Color.FromArgb(164, 175, 169),
        Color.FromArgb(115, 126, 120),
        Color.FromArgb(31, 221, 96),
        Color.FromArgb(51, 232, 113),
        Color.FromArgb(5, 28, 13),
        Color.FromArgb(47, 53, 50),
        Color.FromArgb(59, 66, 62),
        Color.FromArgb(143, 39, 45),
        Color.FromArgb(166, 45, 52),
        Color.FromArgb(255, 164, 168));
  }

  private static bool IsLightTheme()
  {
    try
    {
      using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
      return key?.GetValue("AppsUseLightTheme") is not int value || value != 0;
    }
    catch { return true; }
  }
}

internal enum ButtonTone
{
  Accent,
  Secondary,
  Destructive,
  Ghost
}

internal sealed class ModernButton : Button
{
  private readonly InstallerPalette _palette;
  private ButtonTone _tone;
  private bool _hovered;

  public ModernButton(InstallerPalette palette, ButtonTone tone)
  {
    _palette = palette;
    _tone = tone;
    FlatStyle = FlatStyle.Flat;
    FlatAppearance.BorderSize = 0;
    UseVisualStyleBackColor = false;
    Font = new Font("Segoe UI Semibold", 9.25f, FontStyle.Bold, GraphicsUnit.Point);
    Cursor = Cursors.Hand;
    TabStop = true;
    SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
  }

  [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
  public ButtonTone Tone
  {
    get => _tone;
    set { _tone = value; Invalidate(); }
  }

  protected override void OnMouseEnter(EventArgs e) { _hovered = true; Invalidate(); base.OnMouseEnter(e); }
  protected override void OnMouseLeave(EventArgs e) { _hovered = false; Invalidate(); base.OnMouseLeave(e); }
  protected override void OnEnabledChanged(EventArgs e) { Invalidate(); base.OnEnabledChanged(e); }

  protected override void OnPaint(PaintEventArgs e)
  {
    e.Graphics.Clear(Parent?.BackColor ?? _palette.Window);
    e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
    var (background, foreground) = Colors();
    using var path = RoundedGeometry.Create(ClientRectangle, Math.Min(10, Height / 2));
    using var brush = new SolidBrush(background);
    e.Graphics.FillPath(brush, path);
    TextRenderer.DrawText(
      e.Graphics,
      Text,
      Font,
      ClientRectangle,
      foreground,
      TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
    if (Focused && ShowFocusCues)
    {
      using var pen = new Pen(_tone == ButtonTone.Accent ? _palette.Text : _palette.Accent) { DashStyle = DashStyle.Dot };
      var focus = Rectangle.Inflate(ClientRectangle, -3, -3);
      using var focusPath = RoundedGeometry.Create(focus, 7);
      e.Graphics.DrawPath(pen, focusPath);
    }
  }

  private (Color Background, Color Foreground) Colors()
  {
    if (!Enabled) return (Color.FromArgb(90, _palette.Secondary), _palette.Subtle);
    return _tone switch
    {
      ButtonTone.Accent => (_hovered ? _palette.AccentHover : _palette.Accent, _palette.AccentText),
      ButtonTone.Destructive => (_hovered ? _palette.DangerHover : _palette.Danger, Color.White),
      ButtonTone.Ghost => (_hovered ? _palette.Secondary : _palette.Window, _palette.Text),
      _ => (_hovered ? _palette.SecondaryHover : _palette.Secondary, _palette.Text)
    };
  }
}

internal sealed class ModernCheckBox : CheckBox
{
  private readonly InstallerPalette _palette;
  private bool _hovered;

  public ModernCheckBox(InstallerPalette palette)
  {
    _palette = palette;
    Font = new Font("Segoe UI", 9.5f, FontStyle.Regular, GraphicsUnit.Point);
    ForeColor = palette.Text;
    BackColor = palette.Surface;
    Cursor = Cursors.Hand;
    AutoCheck = true;
    Appearance = Appearance.Normal;
    SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.SupportsTransparentBackColor, true);
  }

  protected override void OnMouseEnter(EventArgs e) { _hovered = true; Invalidate(); base.OnMouseEnter(e); }
  protected override void OnMouseLeave(EventArgs e) { _hovered = false; Invalidate(); base.OnMouseLeave(e); }
  protected override void OnCheckedChanged(EventArgs e) { Invalidate(); base.OnCheckedChanged(e); }

  protected override void OnPaint(PaintEventArgs e)
  {
    e.Graphics.Clear(BackColor);
    e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
    var box = new Rectangle(1, (Height - 20) / 2, 20, 20);
    using var boxPath = RoundedGeometry.Create(box, 6);
    using var background = new SolidBrush(Checked ? _palette.Accent : _hovered ? _palette.Secondary : _palette.Raised);
    using var border = new Pen(Checked ? _palette.Accent : _palette.Border);
    e.Graphics.FillPath(background, boxPath);
    e.Graphics.DrawPath(border, boxPath);
    if (Checked)
    {
      using var pen = new Pen(_palette.AccentText, 2.2f)
      {
        StartCap = LineCap.Round,
        EndCap = LineCap.Round,
        LineJoin = LineJoin.Round
      };
      e.Graphics.DrawLines(pen, [new Point(6, box.Top + 10), new Point(10, box.Top + 14), new Point(16, box.Top + 6)]);
    }
    TextRenderer.DrawText(
      e.Graphics,
      Text,
      Font,
      new Rectangle(32, 0, Width - 34, Height),
      Enabled ? _palette.Text : _palette.Subtle,
      TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.WordBreak | TextFormatFlags.NoPadding);
    if (Focused && ShowFocusCues)
      ControlPaint.DrawFocusRectangle(e.Graphics, new Rectangle(29, 3, Width - 31, Height - 6), _palette.Text, Color.Transparent);
  }
}

internal sealed class ModernProgressBar : Control
{
  private readonly InstallerPalette _palette;
  private int _value;

  public ModernProgressBar(InstallerPalette palette)
  {
    _palette = palette;
    SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
  }

  [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
  public int Value
  {
    get => _value;
    set { _value = Math.Clamp(value, 0, 100); Invalidate(); }
  }

  protected override void OnPaint(PaintEventArgs e)
  {
    e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
    using var track = RoundedGeometry.Create(ClientRectangle, Height / 2);
    using var trackBrush = new SolidBrush(_palette.Raised);
    e.Graphics.FillPath(trackBrush, track);
    var width = (int)Math.Round(ClientSize.Width * Value / 100d);
    if (width <= 0) return;
    var fillRectangle = new Rectangle(0, 0, Math.Max(Height, width), Height);
    using var fill = RoundedGeometry.Create(fillRectangle, Height / 2);
    using var fillBrush = new SolidBrush(_palette.Accent);
    e.Graphics.SetClip(ClientRectangle);
    e.Graphics.FillPath(fillBrush, fill);
    e.Graphics.ResetClip();
  }
}

internal sealed class RoundedPanel : Panel
{
  private readonly Color _fill;
  private readonly Color _border;
  private readonly int _radius;

  public RoundedPanel(Color fill, Color border, int radius)
  {
    _fill = fill;
    _border = border;
    _radius = radius;
    BackColor = fill;
    SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
  }

  protected override void OnPaint(PaintEventArgs e)
  {
    e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
    using var path = RoundedGeometry.Create(ClientRectangle, _radius);
    var previousRegion = Region;
    Region = new Region(path);
    previousRegion?.Dispose();
    using var brush = new SolidBrush(_fill);
    using var pen = new Pen(_border);
    e.Graphics.FillPath(brush, path);
    e.Graphics.DrawPath(pen, path);
  }
}

internal static class RoundedGeometry
{
  public static GraphicsPath Create(Rectangle bounds, int radius)
  {
    var rectangle = Rectangle.Inflate(bounds, -1, -1);
    var diameter = Math.Max(2, Math.Min(radius * 2, Math.Min(rectangle.Width, rectangle.Height)));
    var path = new GraphicsPath();
    path.AddArc(rectangle.Left, rectangle.Top, diameter, diameter, 180, 90);
    path.AddArc(rectangle.Right - diameter, rectangle.Top, diameter, diameter, 270, 90);
    path.AddArc(rectangle.Right - diameter, rectangle.Bottom - diameter, diameter, diameter, 0, 90);
    path.AddArc(rectangle.Left, rectangle.Bottom - diameter, diameter, diameter, 90, 90);
    path.CloseFigure();
    return path;
  }
}

internal static class ModernMessageDialog
{
  public static void ShowError(string title, string message, IWin32Window? owner = null) =>
    Show(title, message, true, owner);

  public static void ShowInformation(string title, string message, IWin32Window? owner = null) =>
    Show(title, message, false, owner);

  private static void Show(string title, string message, bool error, IWin32Window? owner)
  {
    var palette = InstallerPalette.FromSystem();
    using var form = new Form
    {
      Text = title,
      StartPosition = owner is null ? FormStartPosition.CenterScreen : FormStartPosition.CenterParent,
      FormBorderStyle = FormBorderStyle.None,
      MaximizeBox = false,
      MinimizeBox = false,
      ShowInTaskbar = owner is null,
      BackColor = palette.Window,
      ForeColor = palette.Text,
      AutoScaleDimensions = new SizeF(96f, 96f),
      AutoScaleMode = AutoScaleMode.Dpi,
      ClientSize = new Size(480, 300),
      Padding = new Padding(1)
    };
    try { form.Icon = Icon.ExtractAssociatedIcon(Environment.ProcessPath!); }
    catch { }

    var rootLayout = new TableLayoutPanel
    {
      Dock = DockStyle.Fill,
      BackColor = palette.Window,
      Margin = Padding.Empty,
      Padding = Padding.Empty,
      ColumnCount = 1,
      RowCount = 2
    };
    rootLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
    rootLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 52f));
    rootLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));

    var titleBar = new TableLayoutPanel
    {
      Dock = DockStyle.Fill,
      BackColor = palette.Window,
      Margin = Padding.Empty,
      Padding = new Padding(14, 8, 12, 8),
      ColumnCount = 4,
      RowCount = 1
    };
    titleBar.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 26f));
    titleBar.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 12f));
    titleBar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
    titleBar.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 38f));
    titleBar.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
    var icon = new PictureBox
    {
      Dock = DockStyle.Fill,
      Margin = Padding.Empty,
      SizeMode = PictureBoxSizeMode.Zoom,
      BackColor = Color.Transparent,
      Image = form.Icon?.ToBitmap()
    };
    var titleLabel = new Label
    {
      Text = "Dirvexa",
      Font = new Font("Segoe UI", 10.5f, FontStyle.Bold),
      ForeColor = palette.Text,
      BackColor = Color.Transparent,
      Dock = DockStyle.Fill,
      Margin = Padding.Empty,
      TextAlign = ContentAlignment.MiddleLeft
    };
    var close = new ModernButton(palette, ButtonTone.Ghost)
    {
      Text = "×",
      Dock = DockStyle.Fill,
      Margin = new Padding(2, 0, 0, 0),
      DialogResult = DialogResult.OK,
      AccessibleName = "Close message"
    };
    void dragWindow(object? _, MouseEventArgs eventArgs)
    {
      if (eventArgs.Button != MouseButtons.Left) return;
      ReleaseCapture();
      SendMessage(form.Handle, 0xA1, 0x2, 0);
    }
    titleBar.MouseDown += dragWindow;
    titleLabel.MouseDown += dragWindow;
    icon.MouseDown += dragWindow;
    titleBar.Controls.Add(icon, 0, 0);
    titleBar.Controls.Add(titleLabel, 2, 0);
    titleBar.Controls.Add(close, 3, 0);

    var contentHost = new Panel
    {
      Dock = DockStyle.Fill,
      BackColor = palette.Window,
      Margin = Padding.Empty,
      Padding = new Padding(18, 10, 18, 18)
    };
    var card = new RoundedPanel(palette.Surface, palette.Border, 14)
    {
      Dock = DockStyle.Fill,
      Margin = Padding.Empty,
      Padding = new Padding(24, 20, 24, 18)
    };
    var cardLayout = new TableLayoutPanel
    {
      Dock = DockStyle.Fill,
      BackColor = palette.Surface,
      Margin = Padding.Empty,
      Padding = Padding.Empty,
      ColumnCount = 1,
      RowCount = 3
    };
    cardLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
    cardLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 42f));
    cardLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
    cardLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 44f));
    var heading = new Label
    {
      Text = title,
      Font = new Font("Segoe UI", 15f, FontStyle.Bold),
      ForeColor = error ? palette.DangerText : palette.Text,
      BackColor = Color.Transparent,
      Dock = DockStyle.Fill,
      Margin = Padding.Empty,
      TextAlign = ContentAlignment.MiddleLeft
    };
    var body = new Label
    {
      Text = message,
      Font = new Font("Segoe UI", 9.5f),
      ForeColor = palette.Muted,
      BackColor = Color.Transparent,
      Dock = DockStyle.Fill,
      Margin = Padding.Empty,
      Padding = new Padding(0, 4, 0, 8),
      TextAlign = ContentAlignment.TopLeft
    };
    var button = new ModernButton(palette, ButtonTone.Accent)
    {
      Text = "OK",
      Size = new Size(100, 40),
      Margin = Padding.Empty,
      DialogResult = DialogResult.OK
    };
    var actions = new FlowLayoutPanel
    {
      Dock = DockStyle.Fill,
      BackColor = palette.Surface,
      Margin = Padding.Empty,
      Padding = new Padding(0, 2, 0, 2),
      FlowDirection = FlowDirection.RightToLeft,
      WrapContents = false
    };
    actions.Controls.Add(button);
    cardLayout.Controls.Add(heading, 0, 0);
    cardLayout.Controls.Add(body, 0, 1);
    cardLayout.Controls.Add(actions, 0, 2);
    card.Controls.Add(cardLayout);
    contentHost.Controls.Add(card);
    rootLayout.Controls.Add(titleBar, 0, 0);
    rootLayout.Controls.Add(contentHost, 0, 1);
    form.Controls.Add(rootLayout);
    void updateRegion(object? _, EventArgs __)
    {
      using var windowPath = RoundedGeometry.Create(form.ClientRectangle, 14);
      var previousRegion = form.Region;
      form.Region = new Region(windowPath);
      previousRegion?.Dispose();
    }
    form.SizeChanged += updateRegion;
    form.Shown += updateRegion;
    form.AcceptButton = button;
    form.CancelButton = button;
    if (owner is null) form.ShowDialog(); else form.ShowDialog(owner);
  }

  [DllImport("user32.dll")]
  private static extern bool ReleaseCapture();

  [DllImport("user32.dll")]
  private static extern nint SendMessage(nint window, int message, int parameter, int value);
}
