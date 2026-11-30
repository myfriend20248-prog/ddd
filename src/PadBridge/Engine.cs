using System.Diagnostics;
using PadBridge.Core;

namespace PadBridge;

/// <summary>Driver / virtual controller status shown in the UI.</summary>
public enum ControllerStatus
{
    /// <summary>Not tried yet.</summary>
    Unknown,
    /// <summary>ViGEmBus driver is not installed. UI shows an install link.</summary>
    DriverMissing,
    /// <summary>Driver present but connecting failed (message in Engine.LastError).</summary>
    Error,
    /// <summary>Virtual Xbox 360 controller is plugged in.</summary>
    Connected,
}

/// <summary>Read-only snapshot for the UI (polled ~30 times/s by MainForm).</summary>
public sealed record EngineSnapshot(
    ControllerStatus Controller,
    bool Enabled,            // user toggle (F8 / button)
    bool MouseCaptureOn,     // user toggle (F7 / button)
    bool Active,             // Enabled && foreground window matches TargetProcesses && not PadBridge itself
    bool MouseCaptured,      // Active && MouseCaptureOn && Mouse.Enabled: cursor frozen, movement -> right stick
    string ForegroundProcess,// e.g. "RobloxPlayerBeta.exe" ("" if unknown)
    GamepadState State,      // last report sent
    string? LastError,
    string LockedProcess = "", // game PadBridge locked onto when TargetProcesses is empty ("" = waiting for a game window)
    bool Paused = false);      // HoldToPauseKey / Windows key held: PadBridge steps aside

/// <summary>
/// Glue between hooks, mapper and the virtual controller. Owns: the hook thread (InputHook), the output thread
/// (fixed-rate loop at Config.TickRateHz with timeBeginPeriod(1)), the ViGEm controller (VirtualPad).
/// All public members are safe to call from the UI thread.
/// </summary>
/// <remarks>
/// Threading: the hook thread only reads volatile flags (_active, _mouseCaptured, _runtime) and writes the
/// mapper (internally locked), the mouse accumulators (Interlocked) and the toggles. The output thread owns
/// the foreground check, Active/MouseCaptured transitions, the MouseStickMapper and controller submits.
/// </remarks>
public sealed class Engine : IDisposable
{
    private const int DefaultToggleVk = 0x77;      // F8
    private const int DefaultMouseToggleVk = 0x76; // F7
    private const int ForegroundPollMs = 50;
    private const int ClipCheckMs = 250;
    private const int MaxMouseDeltaPerEvent = 2000; // ignore absurd jumps (e.g. someone warped the cursor)

    /// <summary>Immutable per-config state, swapped atomically on reload.</summary>
    private sealed class Runtime
    {
        public required AppConfig Config { get; init; }
        public required InputMapper Mapper { get; init; }
        public required MouseStickMapper Mouse { get; init; }
        public required int ToggleVk { get; init; }
        public required int MouseToggleVk { get; init; }
        public required int PauseVk { get; init; } // -1 = none (Windows keys still pause)
        public required bool Block { get; init; }
        public required bool MouseEnabled { get; init; }
        public required string[] Targets { get; init; } // lower-case names without ".exe"
        public required long PeriodTicks { get; init; } // Stopwatch ticks per output tick

        public bool IsTarget(in ForegroundTracker.Info fg)
        {
            if (fg.IsOwnProcess)
                return false;
            if (Targets.Length == 0)
                return true;
            string name = NormalizeProcessName(fg.ProcessName);
            if (name.Length == 0)
                return false;
            foreach (var t in Targets)
            {
                if (string.Equals(t, name, StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            return false;
        }
    }

    private readonly VirtualPad _pad = new();
    private readonly ForegroundTracker _foreground = new();
    private readonly long _clockStart = Stopwatch.GetTimestamp();
    private readonly object _stateLock = new();

    private volatile Runtime _runtime = null!;
    private InputHook? _hook;
    private Thread? _loop;
    private volatile bool _stop;
    private int _disposed;
    private bool _started;

    // User toggles (written by UI + hook threads)
    private volatile bool _enabled;
    private volatile bool _mouseCaptureOn = true;

    // Derived state (written by the output thread, read by the hook thread / UI)
    private volatile bool _active;
    private volatile bool _mouseCaptured;
    private volatile string _foregroundName = "";
    private volatile bool _forceSubmit = true;

    // Game lock (TargetProcesses empty): the first non-shell, non-PadBridge window that has focus after
    // emulation is turned on becomes "the game"; other windows (browser, desktop...) are left alone.
    private volatile string _lockedName = "";     // normalized (lower-case, no .exe)
    private volatile string _lockedDisplay = "";  // e.g. "RobloxPlayerBeta.exe"
    private static readonly HashSet<string> ShellProcesses = new(StringComparer.OrdinalIgnoreCase)
    {
        "explorer", "searchhost", "searchapp", "searchui", "startmenuexperiencehost", "shellexperiencehost",
        "textinputhost", "lockapp", "taskmgr", "systemsettings",
    };

    // Hold-to-pause (HoldToPauseKey / LWin / RWin)
    private const int VK_LWIN = 0x5B;
    private const int VK_RWIN = 0x5C;
    private volatile bool _pauseKeyDown;
    private volatile bool _lwinDown;
    private volatile bool _rwinDown;
    private bool Paused => _pauseKeyDown || _lwinDown || _rwinDown;

    // Mouse movement accumulated by the hook thread since the last output tick
    private int _accDx;
    private int _accDy;

    // Hook-thread-only state
    private readonly bool[] _passedDown = new bool[256]; // bound inputs whose "down" reached Windows
    private bool _toggleHeld;
    private bool _mouseToggleHeld;

    // Last report (guarded by _stateLock)
    private GamepadState _lastState;

    // Errors
    private volatile string? _hookError;
    private volatile string? _configError;
    private volatile string? _loopError;
    private volatile IReadOnlyList<string> _configProblems = Array.Empty<string>();

    /// <summary>Loads the config right away (never throws: a broken file falls back to defaults, see Snapshot().LastError).</summary>
    public Engine(string configPath)
    {
        ConfigPath = configPath;
        LoadInitialConfig();
    }

    public string ConfigPath { get; }

    /// <summary>Current config (loaded in the constructor, replaced by ReloadConfig).</summary>
    public AppConfig Config { get; private set; } = null!;

    /// <summary>Validation problems from the last (re)load. Empty = OK.</summary>
    public IReadOnlyList<string> ConfigProblems => _configProblems;

    /// <summary>Raised (on a background thread) when Enabled/MouseCaptureOn/Active/Controller status changes. UI must marshal.</summary>
    public event Action? StatusChanged;

    /// <summary>Connects the controller (no throw: failures go to Snapshot), installs hooks, starts the loop.
    /// The config was already loaded by the constructor.</summary>
    public void Start()
    {
        if (_disposed != 0)
            throw new ObjectDisposedException(nameof(Engine));
        if (_started)
            return;
        _started = true;

        _enabled = Config.StartEnabled;
        _mouseCaptureOn = true;

        _pad.Connect();

        _hook = new InputHook(OnKeyboard, OnMouse);
        if (!_hook.Start(out var hookError))
            _hookError = hookError;

        _loop = new Thread(OutputLoop)
        {
            IsBackground = true,
            Name = "PadBridge output",
            Priority = ThreadPriority.AboveNormal,
        };
        _loop.Start();
    }

    public bool Enabled
    {
        get => _enabled;
        set
        {
            if (_enabled != value)
                ResetLock();
            _enabled = value; // the output thread notices the change and raises StatusChanged
        }
    }

    public bool MouseCaptureOn
    {
        get => _mouseCaptureOn;
        set => _mouseCaptureOn = value;
    }

    private void ResetLock()
    {
        _lockedName = "";
        _lockedDisplay = "";
    }

    /// <summary>Re-reads the config file. Returns validation problems (empty = OK). Throws ConfigException on bad JSON.</summary>
    public IReadOnlyList<string> ReloadConfig()
    {
        AppConfig cfg;
        try
        {
            cfg = AppConfig.Load(ConfigPath);
        }
        catch (ConfigException)
        {
            throw;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new ConfigException("Không đọc được file cấu hình: " + ex.Message, ex);
        }

        ApplyConfig(cfg);
        _configError = null;
        return _configProblems;
    }

    /// <summary>Retries connecting the virtual controller (after the user installs the driver).</summary>
    public void ReconnectController()
    {
        _pad.Connect();
        _forceSubmit = true;
        RaiseStatusChanged();
    }

    public EngineSnapshot Snapshot()
    {
        GamepadState state;
        lock (_stateLock)
            state = _lastState;

        return new EngineSnapshot(
            _pad.Status,
            _enabled,
            _mouseCaptureOn,
            _active,
            _mouseCaptured,
            _foregroundName,
            state,
            CurrentError(),
            _lockedDisplay,
            Paused);
    }

    /// <summary>Releases all buttons, unhooks, disconnects the controller. Idempotent.</summary>
    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
            return;

        _stop = true;
        try { _loop?.Join(TimeSpan.FromSeconds(1)); } catch { /* ignore */ }

        _active = false;
        _mouseCaptured = false;
        try { _hook?.Dispose(); } catch { /* ignore */ }
        try { _runtime?.Mapper.ReleaseAll(); } catch { /* ignore */ }
        _pad.Dispose(); // sends a neutral report, then unplugs
    }

    // ------------------------------------------------------------------------------------------
    // Config

    private void LoadInitialConfig()
    {
        AppConfig cfg;
        try
        {
            cfg = AppConfig.Load(ConfigPath);
            _configError = null;
        }
        catch (Exception ex)
        {
            // Keep running with defaults; don't overwrite the user's (broken) file.
            cfg = AppConfig.CreateDefault();
            _configError = ex is ConfigException
                ? ex.Message
                : "Không đọc được file cấu hình, đang dùng cấu hình mặc định: " + ex.Message;
        }
        ApplyConfig(cfg);
    }

    private void ApplyConfig(AppConfig cfg)
    {
        var runtime = BuildRuntime(cfg);
        IReadOnlyList<string> problems;
        try { problems = cfg.Validate(); }
        catch (Exception ex) { problems = new[] { ex.Message }; }

        Config = cfg;
        _configProblems = problems;
        _runtime = runtime; // atomic swap; old mapper is simply dropped
        _forceSubmit = true;
    }

    private static Runtime BuildRuntime(AppConfig cfg)
    {
        int toggle = KeyCodes.TryParse(cfg.ToggleKey, out var t) && t is > 0 and < 256 ? t : DefaultToggleVk;
        int mouseToggle = KeyCodes.TryParse(cfg.MouseToggleKey, out var m) && m is > 0 and < 256 ? m : DefaultMouseToggleVk;
        int hz = Math.Clamp(cfg.TickRateHz, 60, 1000);

        var targets = (cfg.TargetProcesses ?? new List<string>())
            .Select(NormalizeProcessName)
            .Where(s => s.Length > 0)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();

        return new Runtime
        {
            Config = cfg,
            Mapper = new InputMapper(cfg),
            Mouse = new MouseStickMapper(cfg.Mouse ?? new MouseSettings()),
            ToggleVk = toggle,
            MouseToggleVk = mouseToggle,
            PauseVk = KeyCodes.TryParse(cfg.HoldToPauseKey, out var p) && p is > 0 and < 256 && !KeyCodes.IsMouseButton(p) ? p : -1,
            Block = cfg.BlockMappedInput,
            MouseEnabled = cfg.Mouse?.Enabled ?? true,
            Targets = targets,
            PeriodTicks = Math.Max(1, Stopwatch.Frequency / hz),
        };
    }

    /// <summary>"C:\x\RobloxPlayerBeta.exe" / "RobloxPlayerBeta.exe" / "RobloxPlayerBeta" -> "robloxplayerbeta".</summary>
    private static string NormalizeProcessName(string? name)
    {
        if (string.IsNullOrWhiteSpace(name))
            return "";
        string n = name.Trim();
        int slash = n.LastIndexOfAny(new[] { '\\', '/' });
        if (slash >= 0)
            n = n[(slash + 1)..];
        if (n.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
            n = n[..^4];
        return n.ToLowerInvariant();
    }

    // ------------------------------------------------------------------------------------------
    // Hook callbacks (hook thread). Return true = swallow the event.

    private long NowMs() => (Stopwatch.GetTimestamp() - _clockStart) * 1000 / Stopwatch.Frequency;

    /// <summary>Self-test only: treat synthesized (SendInput) events like real ones.</summary>
    internal bool AcceptInjectedInput { get; set; }

    private bool OnKeyboard(int vk, bool down, bool injected)
    {
        if ((injected && !AcceptInjectedInput) || vk <= 0 || vk >= 256)
            return false;

        var rt = _runtime;

        if (vk == rt.ToggleVk)
        {
            if (down)
            {
                if (!_toggleHeld)
                {
                    _toggleHeld = true;
                    ResetLock();
                    _enabled = !_enabled;
                }
            }
            else
            {
                _toggleHeld = false;
            }
            return true;
        }

        if (vk == rt.MouseToggleVk)
        {
            if (down)
            {
                if (!_mouseToggleHeld)
                {
                    _mouseToggleHeld = true;
                    _mouseCaptureOn = !_mouseCaptureOn;
                }
            }
            else
            {
                _mouseToggleHeld = false;
            }
            return true;
        }

        // Hold-to-pause keys always reach Windows (Alt+Tab, Win+D...) and are never bound.
        if (vk == rt.PauseVk || vk == VK_LWIN || vk == VK_RWIN)
        {
            if (vk == rt.PauseVk) _pauseKeyDown = down;
            if (vk == VK_LWIN) _lwinDown = down;
            if (vk == VK_RWIN) _rwinDown = down;
            return false;
        }

        var mapper = rt.Mapper;
        if (!mapper.IsMapped(vk))
            return false;

        bool active = _active && !Paused;

        if (!down)
        {
            mapper.OnInput(vk, false);
            if (_passedDown[vk])
            {
                // Windows saw the key go down, so it must see it go up too (no stuck keys).
                _passedDown[vk] = false;
                return false;
            }
            return active && rt.Block;
        }

        if (active)
        {
            mapper.OnInput(vk, true);
            if (rt.Block)
                return true;
        }
        _passedDown[vk] = true;
        return false;
    }

    private bool OnMouse(int message, int x, int y, int mouseDataHigh, bool injected)
    {
        if (injected && !AcceptInjectedInput)
            return false;

        switch (message)
        {
            case Native.WM_MOUSEMOVE:
                return OnMouseMove(x, y);

            case Native.WM_LBUTTONDOWN: return OnMouseButton(KeyCodes.MouseLeft, true);
            case Native.WM_LBUTTONUP: return OnMouseButton(KeyCodes.MouseLeft, false);
            case Native.WM_RBUTTONDOWN: return OnMouseButton(KeyCodes.MouseRight, true);
            case Native.WM_RBUTTONUP: return OnMouseButton(KeyCodes.MouseRight, false);
            case Native.WM_MBUTTONDOWN: return OnMouseButton(KeyCodes.MouseMiddle, true);
            case Native.WM_MBUTTONUP: return OnMouseButton(KeyCodes.MouseMiddle, false);

            case Native.WM_XBUTTONDOWN:
            case Native.WM_XBUTTONUP:
            {
                int code = mouseDataHigh == Native.XBUTTON1 ? KeyCodes.MouseX1
                    : mouseDataHigh == Native.XBUTTON2 ? KeyCodes.MouseX2
                    : 0;
                return code != 0 && OnMouseButton(code, message == Native.WM_XBUTTONDOWN);
            }

            case Native.WM_MOUSEWHEEL:
            {
                if (!_mouseCaptured || Paused || mouseDataHigh == 0)
                    return false;
                var rt = _runtime;
                int code = mouseDataHigh > 0 ? KeyCodes.WheelUp : KeyCodes.WheelDown;
                return rt.Mapper.OnWheel(code, NowMs()) && rt.Block;
            }

            default:
                return false; // WM_MOUSEHWHEEL etc.
        }
    }

    private bool OnMouseMove(int x, int y)
    {
        if (!_mouseCaptured || Paused)
            return false;

        // Inside a LL hook the cursor has not moved yet: pt - current position = this event's movement.
        if (Native.GetCursorPos(out var cur))
        {
            int dx = x - cur.X;
            int dy = y - cur.Y;
            if (Math.Abs(dx) <= MaxMouseDeltaPerEvent && Math.Abs(dy) <= MaxMouseDeltaPerEvent)
            {
                if (dx != 0) Interlocked.Add(ref _accDx, dx);
                if (dy != 0) Interlocked.Add(ref _accDy, dy);
            }
        }
        return true; // freeze the cursor; the game only sees the right stick
    }

    private bool OnMouseButton(int code, bool down)
    {
        var rt = _runtime;

        // A mouse button may be used as a toggle key too (e.g. a side button).
        if (code == rt.ToggleVk || code == rt.MouseToggleVk)
        {
            if (down)
            {
                if (code == rt.ToggleVk)
                {
                    ResetLock();
                    _enabled = !_enabled;
                }
                else
                    _mouseCaptureOn = !_mouseCaptureOn;
            }
            return true;
        }

        var mapper = rt.Mapper;
        bool mapped = mapper.IsMapped(code);
        if (!mapped)
            return false;

        if (!down)
        {
            mapper.OnInput(code, false); // always release, even if capture ended meanwhile
            if (_passedDown[code])
            {
                _passedDown[code] = false;
                return false;
            }
            return _mouseCaptured && !Paused && rt.Block;
        }

        if (_mouseCaptured && !Paused)
        {
            mapper.OnInput(code, true);
            if (rt.Block)
                return true;
        }
        _passedDown[code] = true;
        return false;
    }

    // ------------------------------------------------------------------------------------------
    // Output loop (output thread)

    private void OutputLoop()
    {
        bool timerRaised = Native.timeBeginPeriod(1) == 0;
        try
        {
            long nextTick = Stopwatch.GetTimestamp();
            long nextForeground = 0;
            long nextClipCheck = 0;
            bool isTarget = false;
            ForegroundTracker.Info fg = default;
            (bool, bool, bool, bool, ControllerStatus, bool, string) lastRaised = (false, false, false, false, ControllerStatus.Unknown, false, "");
            bool firstRaise = true;

            while (!_stop)
            {
                var rt = _runtime;
                try
                {
                    long now = NowMs();

                    if (now >= nextForeground)
                    {
                        fg = _foreground.Query();
                        _foregroundName = fg.ProcessName;
                        nextForeground = now + ForegroundPollMs;
                        RecheckPauseKeys(rt);
                    }
                    isTarget = ResolveTarget(rt, fg);

                    bool active = _enabled && isTarget;
                    bool captured = active && _mouseCaptureOn && rt.MouseEnabled && !Paused;

                    if (active != _active)
                    {
                        if (!active)
                            rt.Mapper.ReleaseAll();
                        _active = active;
                    }

                    if (captured != _mouseCaptured)
                    {
                        if (captured)
                        {
                            CenterCursor(fg.Hwnd);
                            ReleaseTinyClip();
                            nextClipCheck = now + ClipCheckMs;
                        }
                        Interlocked.Exchange(ref _accDx, 0);
                        Interlocked.Exchange(ref _accDy, 0);
                        rt.Mouse.Reset();
                        _mouseCaptured = captured;
                    }
                    else if (captured && now >= nextClipCheck)
                    {
                        ReleaseTinyClip();
                        nextClipCheck = now + ClipCheckMs;
                    }

                    int dx = Interlocked.Exchange(ref _accDx, 0);
                    int dy = Interlocked.Exchange(ref _accDy, 0);

                    float mx = 0, my = 0;
                    if (captured)
                        (mx, my) = rt.Mouse.Update(now, dx, dy);

                    GamepadState state = active ? rt.Mapper.Compute(now, mx, my) : GamepadState.Neutral;

                    GamepadState previous;
                    lock (_stateLock)
                    {
                        previous = _lastState;
                        _lastState = state;
                    }

                    if (state != previous || _forceSubmit)
                    {
                        if (_pad.Submit(state))
                            _forceSubmit = false;
                    }

                    var status = (_enabled, _mouseCaptureOn, active, captured, _pad.Status, Paused, _lockedName);
                    if (firstRaise || status != lastRaised)
                    {
                        firstRaise = false;
                        lastRaised = status;
                        RaiseStatusChanged();
                    }

                    _loopError = null;
                }
                catch (Exception ex)
                {
                    _loopError = "Lỗi vòng lặp xuất tín hiệu: " + ex.Message;
                    Thread.Sleep(100); // avoid a hot loop on a persistent error
                }

                // Fixed-rate wait.
                nextTick += rt.PeriodTicks;
                long nowTicks = Stopwatch.GetTimestamp();
                if (nowTicks - nextTick > rt.PeriodTicks * 4)
                    nextTick = nowTicks; // fell far behind (sleep/suspend): don't try to catch up
                while (!_stop)
                {
                    long remaining = nextTick - Stopwatch.GetTimestamp();
                    if (remaining <= 0)
                        break;
                    if (remaining <= Stopwatch.Frequency / 2000)
                        break; // < 0.5 ms early is fine; never busy-wait
                    Thread.Sleep(1); // ~1 ms thanks to timeBeginPeriod(1)
                }
            }
        }
        catch (Exception ex)
        {
            _loopError = "Vòng lặp xuất tín hiệu đã dừng: " + ex.Message;
        }
        finally
        {
            _active = false;
            _mouseCaptured = false;
            if (timerRaised)
                Native.timeEndPeriod(1);
        }
    }

    /// <summary>
    /// Is the foreground window the game? With TargetProcesses set: match the list. Otherwise lock onto the first
    /// suitable window that has focus while emulation is on (not PadBridge, not the desktop/taskbar/shell).
    /// </summary>
    private bool ResolveTarget(Runtime rt, in ForegroundTracker.Info fg)
    {
        if (rt.Targets.Length > 0)
            return rt.IsTarget(fg);

        if (!_enabled || fg.IsOwnProcess)
            return false;

        string name = NormalizeProcessName(fg.ProcessName);
        if (name.Length == 0)
            return false;

        if (_lockedName.Length == 0)
        {
            if (ShellProcesses.Contains(name))
                return false;
            _lockedDisplay = fg.ProcessName;
            _lockedName = name;
        }
        return string.Equals(name, _lockedName, StringComparison.Ordinal);
    }

    /// <summary>
    /// The key-up of a pause key can be missed (e.g. Alt+Tab into an elevated window, where our hook sees nothing).
    /// Ask Windows for the real key state so PadBridge never stays paused by accident.
    /// </summary>
    private void RecheckPauseKeys(Runtime rt)
    {
        if (!Paused)
            return;
        static bool IsDown(int vk) => (Native.GetAsyncKeyState(vk) & 0x8000) != 0;
        if (_pauseKeyDown && (rt.PauseVk <= 0 || !IsDown(rt.PauseVk))) _pauseKeyDown = false;
        if (_lwinDown && !IsDown(VK_LWIN)) _lwinDown = false;
        if (_rwinDown && !IsDown(VK_RWIN)) _rwinDown = false;
    }

    /// <summary>Puts the cursor in the middle of the game window (kept inside its monitor) so clicks stay in the game.</summary>
    private static void CenterCursor(nint hwnd)
    {
        if (hwnd == 0)
            return;
        try
        {
            nint monitor = Native.MonitorFromWindow(hwnd, Native.MONITOR_DEFAULTTONEAREST);
            var mi = new Native.MONITORINFO { cbSize = (uint)System.Runtime.InteropServices.Marshal.SizeOf<Native.MONITORINFO>() };
            if (monitor == 0 || !Native.GetMonitorInfo(monitor, ref mi))
                return;
            var mon = mi.rcMonitor;

            int cx = (mon.Left + mon.Right) / 2;
            int cy = (mon.Top + mon.Bottom) / 2;
            if (Native.GetWindowRect(hwnd, out var wr) && wr.Right > wr.Left && wr.Bottom > wr.Top)
            {
                cx = (wr.Left + wr.Right) / 2;
                cy = (wr.Top + wr.Bottom) / 2;
            }

            const int Margin = 50;
            cx = Math.Clamp(cx, mon.Left + Margin, Math.Max(mon.Left + Margin, mon.Right - Margin));
            cy = Math.Clamp(cy, mon.Top + Margin, Math.Max(mon.Top + Margin, mon.Bottom - Margin));
            Native.SetCursorPos(cx, cy);
        }
        catch
        {
            // best effort
        }
    }

    /// <summary>If a game confined the cursor to a tiny rectangle, the hook's pt would be clamped: lift the clip.</summary>
    private static void ReleaseTinyClip()
    {
        try
        {
            if (Native.GetClipCursor(out var r) && (r.Right - r.Left < 64 || r.Bottom - r.Top < 64))
                Native.ClipCursor(0);
        }
        catch
        {
            // best effort
        }
    }

    // ------------------------------------------------------------------------------------------

    private string? CurrentError()
    {
        if (_hookError != null)
            return _hookError;
        var status = _pad.Status;
        if ((status is ControllerStatus.DriverMissing or ControllerStatus.Error) && _pad.LastError != null)
            return _pad.LastError;
        return _configError ?? _loopError;
    }

    private void RaiseStatusChanged()
    {
        try
        {
            StatusChanged?.Invoke();
        }
        catch
        {
            // A UI handler must never kill the output thread.
        }
    }
}
