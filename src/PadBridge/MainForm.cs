using System.Diagnostics;
using System.Media;
using PadBridge.Core;

namespace PadBridge;

/// <summary>Main window: status, on/off toggles, live controller preview, bindings, mouse settings, tray icon.</summary>
internal sealed class MainForm : Form
{
    private const string DriverUrl = "https://github.com/nefarius/ViGEmBus/releases/latest";

    private readonly string _configPath;
    private readonly EventWaitHandle _showEvent;
    private readonly string _ownExeName;
    private Engine? _engine;

    // Status
    private readonly Label _lblController = new() { AutoSize = true, Margin = new Padding(0, 6, 8, 0) };
    private readonly LinkLabel _lnkDriver = new() { AutoSize = true, Text = "Tải driver ViGEmBus", Margin = new Padding(0, 6, 8, 0), Visible = false };
    private readonly Button _btnReconnect = new() { AutoSize = true, Text = "Thử kết nối lại", Visible = false };
    private readonly Label _lblDriverHelp = new() { AutoSize = true, Visible = false, MaximumSize = new Size(760, 0), Margin = new Padding(0, 2, 0, 4) };
    private readonly Label _lblActive = new() { AutoSize = true, Margin = new Padding(0, 4, 0, 0) };
    private readonly Label _lblMouse = new() { AutoSize = true, Margin = new Padding(0, 2, 0, 0) };
    private readonly Label _lblForeground = new() { AutoSize = true, Margin = new Padding(0, 2, 0, 2) };

    // Toggles
    private readonly Button _btnToggle = new() { Size = new Size(250, 44), FlatStyle = FlatStyle.Flat, Margin = new Padding(0, 4, 10, 4) };
    private readonly CheckBox _chkMouse = new() { Appearance = Appearance.Button, Size = new Size(220, 44), TextAlign = ContentAlignment.MiddleCenter, Margin = new Padding(0, 4, 10, 4) };
    private readonly Label _lblHint = new() { AutoSize = true, Margin = new Padding(0, 8, 0, 0), MaximumSize = new Size(280, 0) };

    // Middle
    private readonly ControllerView _controllerView = new() { Dock = DockStyle.Fill, Margin = new Padding(0, 0, 6, 0) };
    private readonly ListView _lstBindings = new()
    {
        Dock = DockStyle.Fill,
        View = View.Details,
        FullRowSelect = true,
        HeaderStyle = ColumnHeaderStyle.Nonclickable,
        MultiSelect = false,
        HideSelection = true,
    };

    // Mouse settings
    private readonly TrackBar _trkSensitivity = new() { Minimum = 1, Maximum = 100, TickFrequency = 10, SmallChange = 1, LargeChange = 5, Dock = DockStyle.Fill, Value = 10 };
    private readonly Label _lblSensitivityValue = new() { AutoSize = true, Margin = new Padding(6, 10, 0, 0) };
    private readonly NumericUpDown _numAntiDeadzone = new() { Minimum = 0, Maximum = 0.9m, Increment = 0.01m, DecimalPlaces = 2, Width = 70, Value = 0.20m };

    // Bottom
    private readonly Button _btnOpenConfig = new() { AutoSize = true, Text = "Mở file cấu hình" };
    private readonly Button _btnReload = new() { AutoSize = true, Text = "Tải lại cấu hình" };
    private readonly Button _btnOpenFolder = new() { AutoSize = true, Text = "Mở thư mục" };

    // Tray
    private readonly NotifyIcon _tray;
    private readonly ContextMenuStrip _trayMenu = new();
    private readonly ToolStripMenuItem _miToggle = new();
    private readonly Icon _iconOn = AppIcon.Enabled();
    private readonly Icon _iconOff = AppIcon.Disabled();
    private readonly Icon _trayIconOn = AppIcon.Enabled(SystemInformation.SmallIconSize);
    private readonly Icon _trayIconOff = AppIcon.Disabled(SystemInformation.SmallIconSize);

    private readonly System.Windows.Forms.Timer _pollTimer = new() { Interval = 33 };
    private readonly System.Windows.Forms.Timer _settingsDebounce = new() { Interval = 400 };
    private RegisteredWaitHandle? _showWait;

    private bool _exitRequested;
    private bool _balloonShown;
    private bool? _lastEnabled;
    private bool _suppressUiEvents;
    private bool _sensitivityDirty;
    private bool _antiDeadzoneDirty;
    private string _lastTrayText = "";

    public MainForm(string configPath, EventWaitHandle showEvent)
    {
        _configPath = configPath;
        _showEvent = showEvent;
        _ownExeName = Path.GetFileName(Environment.ProcessPath ?? "PadBridge.exe");

        _tray = new NotifyIcon
        {
            Icon = _trayIconOff,
            Text = "PadBridge",
            Visible = true,
            ContextMenuStrip = _trayMenu,
        };

        BuildLayout();
        WireEvents();
    }

    // ------------------------------------------------------------------ layout

    private void BuildLayout()
    {
        SuspendLayout();
        AutoScaleDimensions = new SizeF(96F, 96F);
        AutoScaleMode = AutoScaleMode.Dpi;
        Text = "PadBridge - Bàn phím & chuột thành tay cầm Xbox";
        Icon = _iconOff;
        StartPosition = FormStartPosition.CenterScreen;
        ClientSize = new Size(820, 660);
        MinimumSize = new Size(720, 600);

        var bold = new Font(Font, FontStyle.Bold);
        _lblController.Font = bold;
        _lblActive.Font = bold;
        _btnToggle.Font = new Font(Font.FontFamily, 11f, FontStyle.Bold);
        _chkMouse.Font = new Font(Font.FontFamily, 10f, FontStyle.Bold);
        _lblDriverHelp.Text =
            "PadBridge cần driver miễn phí ViGEmBus để tạo tay cầm Xbox ảo. Bấm \"Tải driver ViGEmBus\", tải file " +
            "ViGEmBus_..._x64_x86_arm64.exe, cài đặt, rồi bấm \"Thử kết nối lại\".";
        _lblHint.Text = "Bấm vào cửa sổ game rồi nhấn phím bật/tắt. Khi giả lập đang chạy, chuột bị giữ lại để xoay camera.";

        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 5,
            Padding = new Padding(10),
        };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        // Row 0: status
        var statusBox = new GroupBox { Text = "Trạng thái", Dock = DockStyle.Fill, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Padding = new Padding(8, 4, 8, 6) };
        var statusLayout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink };
        var controllerRow = new FlowLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = false, Margin = Padding.Empty };
        controllerRow.Controls.AddRange([_lblController, _lnkDriver, _btnReconnect]);
        statusLayout.Controls.Add(controllerRow);
        statusLayout.Controls.Add(_lblDriverHelp);
        statusLayout.Controls.Add(_lblActive);
        statusLayout.Controls.Add(_lblMouse);
        statusLayout.Controls.Add(_lblForeground);
        statusBox.Controls.Add(statusLayout);
        root.Controls.Add(statusBox, 0, 0);

        // Row 1: big toggles
        var toggleRow = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = false, Margin = new Padding(0, 6, 0, 6) };
        toggleRow.Controls.AddRange([_btnToggle, _chkMouse, _lblHint]);
        root.Controls.Add(toggleRow, 0, 1);

        // Row 2: controller preview + bindings
        var middle = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Margin = Padding.Empty };
        middle.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 58));
        middle.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 42));
        middle.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        var previewBox = new GroupBox { Text = "Tay cầm ảo (xem trực tiếp)", Dock = DockStyle.Fill, Padding = new Padding(6) };
        previewBox.Controls.Add(_controllerView);
        var bindingsBox = new GroupBox { Text = "Phím đang gán", Dock = DockStyle.Fill, Padding = new Padding(6) };
        _lstBindings.Columns.Add("Phím / chuột", 140);
        _lstBindings.Columns.Add("Nút tay cầm", 170);
        bindingsBox.Controls.Add(_lstBindings);
        middle.Controls.Add(previewBox, 0, 0);
        middle.Controls.Add(bindingsBox, 1, 0);
        root.Controls.Add(middle, 0, 2);

        // Row 3: mouse settings
        var mouseBox = new GroupBox { Text = "Chuột → cần phải", Dock = DockStyle.Fill, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Padding = new Padding(8, 4, 8, 4) };
        var mouseLayout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 3, RowCount = 2, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink };
        mouseLayout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        mouseLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        mouseLayout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        mouseLayout.Controls.Add(new Label { Text = "Độ nhạy chuột:", AutoSize = true, Margin = new Padding(0, 10, 8, 0) }, 0, 0);
        mouseLayout.Controls.Add(_trkSensitivity, 1, 0);
        mouseLayout.Controls.Add(_lblSensitivityValue, 2, 0);
        mouseLayout.Controls.Add(new Label { Text = "Bù vùng chết (anti-deadzone):", AutoSize = true, Margin = new Padding(0, 6, 8, 0) }, 0, 1);
        var adzRow = new FlowLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = false, Margin = Padding.Empty };
        adzRow.Controls.Add(_numAntiDeadzone);
        adzRow.Controls.Add(new Label
        {
            AutoSize = true,
            Margin = new Padding(8, 6, 0, 0),
            Text = "Chuột vừa nhích là cần gạt nhảy ngay tới mức này, để vượt qua vùng chết của game (0.20 = 20%).",
        });
        mouseLayout.Controls.Add(adzRow, 1, 1);
        mouseLayout.SetColumnSpan(adzRow, 2);
        mouseBox.Controls.Add(mouseLayout);
        root.Controls.Add(mouseBox, 0, 3);

        // Row 4: config buttons
        var bottom = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = false, Margin = new Padding(0, 6, 0, 0) };
        bottom.Controls.AddRange([_btnOpenConfig, _btnReload, _btnOpenFolder]);
        root.Controls.Add(bottom, 0, 4);

        Controls.Add(root);

        // Tray menu
        var miShow = new ToolStripMenuItem("Hiện cửa sổ", null, (_, _) => ShowFromTray());
        miShow.Font = new Font(miShow.Font, FontStyle.Bold);
        var miExit = new ToolStripMenuItem("Thoát", null, (_, _) => ExitApp());
        _miToggle.Click += (_, _) => ToggleEnabled();
        _trayMenu.Items.AddRange([_miToggle, miShow, new ToolStripSeparator(), miExit]);

        UpdateToggleTexts(enabled: false);
        UpdateSensitivityLabel();
        ResumeLayout(false);
        PerformLayout();
    }

    private void WireEvents()
    {
        _btnToggle.Click += (_, _) => ToggleEnabled();
        _chkMouse.CheckedChanged += (_, _) =>
        {
            if (_suppressUiEvents || _engine is null) return;
            _engine.MouseCaptureOn = _chkMouse.Checked;
            PollEngine();
        };
        _lnkDriver.LinkClicked += (_, _) => OpenUrl(DriverUrl);
        _btnReconnect.Click += (_, _) => ReconnectController();
        _btnOpenConfig.Click += (_, _) => OpenConfigInNotepad();
        _btnReload.Click += (_, _) => ReloadConfigWithUi(quiet: false);
        _btnOpenFolder.Click += (_, _) => OpenConfigFolder();

        _trkSensitivity.ValueChanged += (_, _) =>
        {
            UpdateSensitivityLabel();
            if (_suppressUiEvents) return;
            _sensitivityDirty = true;
            _settingsDebounce.Stop();
            _settingsDebounce.Start();
        };
        _numAntiDeadzone.ValueChanged += (_, _) =>
        {
            if (_suppressUiEvents) return;
            _antiDeadzoneDirty = true;
            _settingsDebounce.Stop();
            _settingsDebounce.Start();
        };
        _settingsDebounce.Tick += (_, _) => ApplyMouseSettings();

        _pollTimer.Tick += (_, _) => PollEngine();
        _tray.DoubleClick += (_, _) => ShowFromTray();
    }

    // ------------------------------------------------------------------ lifecycle

    protected override void OnLoad(EventArgs e)
    {
        base.OnLoad(e);

        // Let a second launch bring this window back.
        _showWait = ThreadPool.RegisterWaitForSingleObject(_showEvent, (_, _) =>
        {
            if (IsDisposed || !IsHandleCreated) return;
            try
            {
                BeginInvoke(new MethodInvoker(ShowFromTray));
            }
            catch (InvalidOperationException)
            {
            }
        }, null, Timeout.Infinite, executeOnlyOnce: false);

        if (!EnsureConfigReadable())
        {
            _exitRequested = true;
            BeginInvoke(new MethodInvoker(Close));
            return;
        }

        StartEngine();
    }

    private void StartEngine()
    {
        for (int attempt = 0; attempt < 2; attempt++)
        {
            try
            {
                _engine = new Engine(_configPath);
                Program.CurrentEngine = _engine;
                _engine.StatusChanged += OnEngineStatusChanged;
                _engine.Start();
                break;
            }
            catch (ConfigException ex)
            {
                DisposeEngine();
                if (attempt > 0 || !AskResetConfig(ex.Message))
                {
                    _exitRequested = true;
                    BeginInvoke(new MethodInvoker(Close));
                    return;
                }
                if (!TryResetConfigToDefault())
                {
                    _exitRequested = true;
                    BeginInvoke(new MethodInvoker(Close));
                    return;
                }
            }
            catch (Exception ex)
            {
                Program.WriteLog(ex);
                MessageBox.Show(this, "Không khởi động được PadBridge:\n\n" + ex.Message + $"\n\nChi tiết: {Program.LogPath}",
                    "PadBridge - Lỗi", MessageBoxButtons.OK, MessageBoxIcon.Error);
                break;
            }
        }

        if (_engine?.Config is { } cfg)
        {
            ShowProblems(SafeValidate(cfg));
            RefreshFromConfig();
        }

        PollEngine();
        _pollTimer.Start();
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        if (WindowState == FormWindowState.Minimized && Visible)
        {
            Hide();
            ShowBalloonOnce();
        }
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (!_exitRequested && e.CloseReason == CloseReason.UserClosing)
        {
            // The X button only hides the window; "Thoát" in the tray menu really quits.
            e.Cancel = true;
            Hide();
            ShowBalloonOnce();
            return;
        }
        base.OnFormClosing(e);
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        _pollTimer.Stop();
        _settingsDebounce.Stop();
        DisposeEngine();
        _tray.Visible = false;
        base.OnFormClosed(e);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _pollTimer.Dispose();
            _settingsDebounce.Dispose();
            _showWait?.Unregister(null);
            _showWait = null;
            DisposeEngine();
            _tray.Visible = false;
            _tray.Dispose();
            _trayMenu.Dispose();
            _iconOn.Dispose();
            _iconOff.Dispose();
            _trayIconOn.Dispose();
            _trayIconOff.Dispose();
        }
        base.Dispose(disposing);
    }

    private void DisposeEngine()
    {
        var engine = _engine;
        _engine = null;
        if (engine is null) return;
        engine.StatusChanged -= OnEngineStatusChanged;
        try
        {
            engine.Dispose();
        }
        catch (Exception ex)
        {
            Program.WriteLog(ex);
        }
        if (ReferenceEquals(Program.CurrentEngine, engine))
            Program.CurrentEngine = null;
    }

    private void ExitApp()
    {
        _exitRequested = true;
        Close();
    }

    private void ShowFromTray()
    {
        if (IsDisposed) return;
        Show();
        if (WindowState == FormWindowState.Minimized)
            WindowState = FormWindowState.Normal;
        Activate();
        BringToFront();
        PollEngine();
    }

    private void ShowBalloonOnce()
    {
        if (_balloonShown) return;
        _balloonShown = true;
        string key = _engine?.Config?.ToggleKey ?? "F8";
        _tray.ShowBalloonTip(4000, "PadBridge vẫn đang chạy",
            $"PadBridge đã thu nhỏ xuống khay hệ thống. Nhấn {key} để bật/tắt giả lập. Chuột phải vào biểu tượng để thoát.",
            ToolTipIcon.Info);
    }

    // ------------------------------------------------------------------ engine status

    private void OnEngineStatusChanged()
    {
        // Raised on a background thread.
        if (IsDisposed || Disposing || !IsHandleCreated) return;
        try
        {
            BeginInvoke(new MethodInvoker(PollEngine));
        }
        catch (InvalidOperationException)
        {
            // Includes ObjectDisposedException: the window is going away.
        }
    }

    private void PollEngine()
    {
        if (_engine is null || IsDisposed) return;
        EngineSnapshot snap;
        try
        {
            snap = _engine.Snapshot();
        }
        catch (Exception)
        {
            return;
        }

        UpdateEnabledState(snap.Enabled);
        UpdateTrayText(snap);

        if (!Visible || WindowState == FormWindowState.Minimized) return;

        UpdateStatusLabels(snap);
        _controllerView.State = snap.State;
        _controllerView.Active = snap.Active;

        if (_chkMouse.Checked != snap.MouseCaptureOn)
        {
            _suppressUiEvents = true;
            _chkMouse.Checked = snap.MouseCaptureOn;
            _suppressUiEvents = false;
        }
    }

    private void UpdateEnabledState(bool enabled)
    {
        if (_lastEnabled == enabled) return;
        bool firstUpdate = _lastEnabled is null;
        _lastEnabled = enabled;

        UpdateToggleTexts(enabled);
        Icon = enabled ? _iconOn : _iconOff;
        _tray.Icon = enabled ? _trayIconOn : _trayIconOff;

        if (!firstUpdate)
        {
            // Audible cue so the user knows the state while a fullscreen game hides this window.
            if (enabled) SystemSounds.Asterisk.Play();
            else SystemSounds.Exclamation.Play();
        }
    }

    private void UpdateToggleTexts(bool enabled)
    {
        string key = _engine?.Config?.ToggleKey ?? "F8";
        string mouseKey = _engine?.Config?.MouseToggleKey ?? "F7";

        _btnToggle.Text = enabled ? $"TẮT giả lập ({key})" : $"BẬT giả lập ({key})";
        _btnToggle.BackColor = enabled ? Color.FromArgb(220, 80, 70) : Color.FromArgb(40, 160, 80);
        _btnToggle.ForeColor = Color.White;
        _btnToggle.FlatAppearance.BorderSize = 0;
        _miToggle.Text = enabled ? $"Tắt giả lập ({key})" : $"Bật giả lập ({key})";
        _chkMouse.Text = $"Chuột → cần phải ({mouseKey})";
    }

    private void UpdateTrayText(EngineSnapshot snap)
    {
        string key = _engine?.Config?.ToggleKey ?? "F8";
        string text = !snap.Enabled ? $"PadBridge - TẮT ({key} để bật)"
            : snap.Active ? "PadBridge - ĐANG HOẠT ĐỘNG"
            : "PadBridge - BẬT, đang chờ cửa sổ game";
        if (snap.Controller != ControllerStatus.Connected)
            text = "PadBridge - chưa có tay cầm ảo";
        if (text.Length > 63) text = text[..63];
        if (text == _lastTrayText) return;
        _lastTrayText = text;
        _tray.Text = text;
    }

    private void UpdateStatusLabels(EngineSnapshot snap)
    {
        var cfg = _engine?.Config;
        string toggleKey = cfg?.ToggleKey ?? "F8";
        string mouseKey = cfg?.MouseToggleKey ?? "F7";

        // Controller / driver
        switch (snap.Controller)
        {
            case ControllerStatus.Connected:
                SetLabel(_lblController, "✔ Tay cầm Xbox 360 ảo đã kết nối", Color.FromArgb(20, 130, 50));
                break;
            case ControllerStatus.DriverMissing:
                SetLabel(_lblController, "✖ Chưa cài driver ViGEmBus", Color.FromArgb(200, 40, 30));
                break;
            case ControllerStatus.Error:
                SetLabel(_lblController, "✖ Lỗi tạo tay cầm ảo: " + (snap.LastError ?? "không rõ"), Color.FromArgb(200, 40, 30));
                break;
            default:
                SetLabel(_lblController, "… Đang kiểm tra driver", SystemColors.ControlText);
                break;
        }
        bool missing = snap.Controller == ControllerStatus.DriverMissing;
        SetVisible(_lnkDriver, missing);
        SetVisible(_lblDriverHelp, missing);
        SetVisible(_btnReconnect, snap.Controller is ControllerStatus.DriverMissing or ControllerStatus.Error);

        // Active state
        string fg = string.IsNullOrEmpty(snap.ForegroundProcess) ? "(không rõ)" : snap.ForegroundProcess;
        if (!snap.Enabled)
        {
            SetLabel(_lblActive, $"○ Giả lập đang TẮT — bấm vào cửa sổ game rồi nhấn {toggleKey} để bật", Color.DimGray);
        }
        else if (snap.Active && snap.Paused)
        {
            SetLabel(_lblActive, $"◐ Đang giữ {PauseKeyName(cfg)} — PadBridge tạm nhường bàn phím và chuột", Color.FromArgb(200, 120, 0));
        }
        else if (snap.Active)
        {
            string where = string.IsNullOrEmpty(snap.LockedProcess) ? "" : $" trong {snap.LockedProcess}";
            SetLabel(_lblActive, $"● ĐANG HOẠT ĐỘNG{where} — game đang thấy tay cầm Xbox", Color.FromArgb(20, 130, 50));
        }
        else if (string.Equals(snap.ForegroundProcess, _ownExeName, StringComparison.OrdinalIgnoreCase))
        {
            string where = string.IsNullOrEmpty(snap.LockedProcess) ? "cửa sổ game" : snap.LockedProcess;
            SetLabel(_lblActive, $"◐ Tạm dừng vì đang chọn cửa sổ PadBridge — hãy bấm vào {where}", Color.FromArgb(200, 120, 0));
        }
        else if (cfg is { TargetProcesses.Count: > 0 })
        {
            SetLabel(_lblActive, "◐ Đang chờ cửa sổ game: " + string.Join(", ", cfg.TargetProcesses), Color.FromArgb(200, 120, 0));
        }
        else if (!string.IsNullOrEmpty(snap.LockedProcess))
        {
            SetLabel(_lblActive, $"◐ Tạm dừng — chỉ hoạt động trong {snap.LockedProcess}. Muốn đổi game: nhấn {toggleKey} hai lần trong game mới", Color.FromArgb(200, 120, 0));
        }
        else
        {
            SetLabel(_lblActive, "◐ Đã BẬT — hãy bấm vào cửa sổ game để bắt đầu", Color.FromArgb(200, 120, 0));
        }

        string mouseText;
        if (cfg is { Mouse.Enabled: false })
            mouseText = "Chuột → cần phải: đã tắt trong file cấu hình (mouse.enabled = false)";
        else if (snap.MouseCaptured)
            mouseText = $"Chuột đang điều khiển cần phải (con trỏ bị giữ lại). Giữ {PauseKeyName(cfg)} để dùng chuột tạm thời, nhấn {mouseKey} để nhả hẳn.";
        else if (!snap.MouseCaptureOn)
            mouseText = $"Chuột đang tự do (dùng bình thường). Nhấn {mouseKey} để chuột điều khiển cần phải.";
        else
            mouseText = "Chuột sẽ điều khiển cần phải khi giả lập hoạt động trong cửa sổ game.";
        SetLabel(_lblMouse, mouseText, SystemColors.ControlText);

        SetLabel(_lblForeground, "Cửa sổ đang chọn: " + fg, SystemColors.GrayText);
    }

    private static string PauseKeyName(PadBridge.Core.AppConfig? cfg)
    {
        string key = cfg?.HoldToPauseKey ?? "LAlt";
        if (string.IsNullOrEmpty(key)) return "phím Windows";
        return key.Equals("LAlt", StringComparison.OrdinalIgnoreCase) ? "Alt trái" : key;
    }

    private static void SetLabel(Label label, string text, Color color)
    {
        if (label.Text != text) label.Text = text;
        if (label.ForeColor != color) label.ForeColor = color;
    }

    private static void SetVisible(Control c, bool visible)
    {
        if (c.Visible != visible) c.Visible = visible;
    }

    private void ToggleEnabled()
    {
        if (_engine is null) return;
        _engine.Enabled = !_engine.Enabled;
        PollEngine();
    }

    private void ReconnectController()
    {
        if (_engine is null) return;
        Cursor = Cursors.WaitCursor;
        try
        {
            _engine.ReconnectController();
        }
        catch (Exception ex)
        {
            Program.WriteLog(ex);
            MessageBox.Show(this, "Kết nối lại thất bại:\n\n" + ex.Message, "PadBridge", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
        finally
        {
            Cursor = Cursors.Default;
        }
        PollEngine();
    }

    // ------------------------------------------------------------------ config

    /// <summary>Makes sure config.json parses before the engine starts; offers to reset a broken file.</summary>
    private bool EnsureConfigReadable()
    {
        while (true)
        {
            try
            {
                AppConfig.Load(_configPath); // writes the default file when missing
                return true;
            }
            catch (ConfigException ex)
            {
                if (!AskResetConfig(ex.Message)) return false;
                if (!TryResetConfigToDefault()) return false;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                Program.WriteLog(ex);
                MessageBox.Show(this, $"Không đọc/ghi được file cấu hình:\n{_configPath}\n\n{ex.Message}",
                    "PadBridge - Lỗi", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return false;
            }
        }
    }

    private bool AskResetConfig(string error)
    {
        var answer = MessageBox.Show(this,
            "File cấu hình bị lỗi:\n\n" + error +
            "\n\nBạn có muốn khôi phục cấu hình mặc định không?\n" +
            "File cũ sẽ được giữ lại với tên config.json.bak.\n\n" +
            "Chọn \"No\" để tự sửa file.",
            "PadBridge - Cấu hình lỗi", MessageBoxButtons.YesNo, MessageBoxIcon.Warning);
        return answer == DialogResult.Yes;
    }

    private bool TryResetConfigToDefault()
    {
        try
        {
            if (File.Exists(_configPath))
                File.Copy(_configPath, _configPath + ".bak", overwrite: true);
            AppConfig.CreateDefault().Save(_configPath);
            return true;
        }
        catch (Exception ex)
        {
            Program.WriteLog(ex);
            MessageBox.Show(this, "Không khôi phục được cấu hình mặc định:\n\n" + ex.Message,
                "PadBridge - Lỗi", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return false;
        }
    }

    private void ReloadConfigWithUi(bool quiet)
    {
        if (_engine is null) return;
        try
        {
            var problems = _engine.ReloadConfig();
            if (problems.Count > 0)
                ShowProblems(problems);
            else if (!quiet)
                _tray.ShowBalloonTip(2000, "PadBridge", "Đã tải lại cấu hình.", ToolTipIcon.Info);
        }
        catch (ConfigException ex)
        {
            if (AskResetConfig(ex.Message) && TryResetConfigToDefault())
            {
                try
                {
                    ShowProblems(_engine.ReloadConfig());
                }
                catch (ConfigException ex2)
                {
                    MessageBox.Show(this, ex2.Message, "PadBridge - Cấu hình lỗi", MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            }
        }
        catch (Exception ex)
        {
            Program.WriteLog(ex);
            MessageBox.Show(this, "Không tải lại được cấu hình:\n\n" + ex.Message, "PadBridge - Lỗi", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        RefreshFromConfig();
        PollEngine();
    }

    private void ShowProblems(IReadOnlyList<string> problems)
    {
        if (problems.Count == 0) return;
        const int max = 15;
        string list = "• " + string.Join("\n• ", problems.Take(max));
        if (problems.Count > max) list += $"\n… và {problems.Count - max} lỗi khác";
        MessageBox.Show(this,
            "File cấu hình có vài chỗ chưa đúng (những dòng này sẽ bị bỏ qua):\n\n" + list +
            "\n\nBấm \"Mở file cấu hình\" để sửa, rồi bấm \"Tải lại cấu hình\".",
            "PadBridge - Cấu hình", MessageBoxButtons.OK, MessageBoxIcon.Warning);
    }

    private static IReadOnlyList<string> SafeValidate(AppConfig cfg)
    {
        try
        {
            return cfg.Validate();
        }
        catch (Exception)
        {
            return [];
        }
    }

    /// <summary>Refreshes everything that depends on the loaded config (bindings list, mouse controls, key names).</summary>
    private void RefreshFromConfig()
    {
        var cfg = _engine?.Config;
        if (cfg is null) return;

        UpdateToggleTexts(_lastEnabled ?? false);

        _lstBindings.BeginUpdate();
        _lstBindings.Items.Clear();
        var rows = cfg.Bindings
            .Select(kv => (Key: kv.Key, Ok: PadTargets.TryParse(kv.Value, out var t), Target: t, Raw: kv.Value))
            .OrderBy(r => r.Ok ? (int)r.Target : int.MaxValue)
            .ThenBy(r => r.Key, StringComparer.OrdinalIgnoreCase);
        foreach (var r in rows)
        {
            var item = new ListViewItem(DisplayKey(r.Key));
            item.SubItems.Add(r.Ok ? PadTargets.Describe(r.Target) : "⚠ không hiểu: " + r.Raw);
            if (!r.Ok) item.ForeColor = Color.Firebrick;
            _lstBindings.Items.Add(item);
        }
        var hotkey1 = new ListViewItem(cfg.ToggleKey) { ForeColor = SystemColors.GrayText };
        hotkey1.SubItems.Add("(phím tắt) Bật/tắt giả lập");
        var hotkey2 = new ListViewItem(cfg.MouseToggleKey) { ForeColor = SystemColors.GrayText };
        hotkey2.SubItems.Add("(phím tắt) Bắt/nhả chuột");
        _lstBindings.Items.Add(hotkey1);
        _lstBindings.Items.Add(hotkey2);
        if (!string.IsNullOrEmpty(cfg.HoldToPauseKey))
        {
            var hotkey3 = new ListViewItem(cfg.HoldToPauseKey + " (giữ)") { ForeColor = SystemColors.GrayText };
            hotkey3.SubItems.Add("(phím tắt) Tạm nhường bàn phím/chuột cho Windows, ví dụ Alt+Tab");
            _lstBindings.Items.Add(hotkey3);
        }
        _lstBindings.EndUpdate();

        _suppressUiEvents = true;
        try
        {
            int sens = (int)Math.Round(cfg.Mouse.Sensitivity * 10);
            _trkSensitivity.Value = Math.Clamp(sens, _trkSensitivity.Minimum, _trkSensitivity.Maximum);
            _numAntiDeadzone.Value = Math.Clamp((decimal)Math.Round(cfg.Mouse.AntiDeadzone, 2), _numAntiDeadzone.Minimum, _numAntiDeadzone.Maximum);
        }
        finally
        {
            _suppressUiEvents = false;
        }
        UpdateSensitivityLabel();
    }

    private static string DisplayKey(string key)
    {
        string canonical = KeyCodes.TryParse(key, out int code) ? KeyCodes.GetName(code) : key;
        return canonical switch
        {
            "MouseLeft" => "Chuột trái",
            "MouseRight" => "Chuột phải",
            "MouseMiddle" => "Chuột giữa (bấm con lăn)",
            "MouseX1" => "Chuột nút phụ 1",
            "MouseX2" => "Chuột nút phụ 2",
            "WheelUp" => "Lăn chuột lên",
            "WheelDown" => "Lăn chuột xuống",
            _ => canonical,
        };
    }

    private void UpdateSensitivityLabel()
    {
        double shown = _engine?.Config is { } cfg && !_sensitivityDirty && cfg.Mouse.Sensitivity > _trkSensitivity.Maximum / 10.0
            ? cfg.Mouse.Sensitivity
            : _trkSensitivity.Value / 10.0;
        _lblSensitivityValue.Text = $"{shown:0.0}×";
    }

    /// <summary>Writes the sensitivity / anti-deadzone controls into config.json and reloads it.</summary>
    private void ApplyMouseSettings()
    {
        _settingsDebounce.Stop();
        if (_engine is null) return;
        try
        {
            // Start from the file on disk so edits made in Notepad are not overwritten.
            // Only the control the user touched is written, so values outside the slider range survive.
            var cfg = AppConfig.Load(_configPath);
            if (_sensitivityDirty) cfg.Mouse.Sensitivity = _trkSensitivity.Value / 10.0;
            if (_antiDeadzoneDirty) cfg.Mouse.AntiDeadzone = (double)_numAntiDeadzone.Value;
            _sensitivityDirty = _antiDeadzoneDirty = false;
            cfg.Save(_configPath);
        }
        catch (ConfigException ex)
        {
            MessageBox.Show(this, "Không lưu được vì file cấu hình đang bị lỗi:\n\n" + ex.Message +
                "\n\nHãy sửa file rồi bấm \"Tải lại cấu hình\".", "PadBridge - Cấu hình lỗi", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            MessageBox.Show(this, "Không ghi được file cấu hình:\n\n" + ex.Message, "PadBridge - Lỗi", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return;
        }
        ReloadConfigWithUi(quiet: true);
    }

    private void OpenConfigInNotepad()
    {
        try
        {
            if (!File.Exists(_configPath))
                AppConfig.CreateDefault().Save(_configPath);
            Process.Start(new ProcessStartInfo("notepad.exe", $"\"{_configPath}\"") { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, "Không mở được file cấu hình:\n\n" + ex.Message, "PadBridge", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    private void OpenConfigFolder()
    {
        try
        {
            Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{_configPath}\"") { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, "Không mở được thư mục:\n\n" + ex.Message, "PadBridge", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    private void OpenUrl(string url)
    {
        try
        {
            Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, $"Không mở được trình duyệt. Hãy tự mở địa chỉ:\n{url}\n\n{ex.Message}", "PadBridge",
                MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
    }
}
