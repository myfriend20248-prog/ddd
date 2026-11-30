using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using PadBridge.Core;

namespace PadBridge;

/// <summary>
/// Headless smoke test for real Windows (used by CI, also handy on a user's PC):
///   PadBridge.exe --selftest [logPath] [--require-driver]
/// Checks that the hooks install and receive input, the foreground lookup works, the Engine starts/stops,
/// and - when the ViGEmBus driver is present - that a report sent to the virtual controller is read back
/// through XInput. Writes a log and exits with 0 (pass) or 1 (fail). Never shows UI.
/// </summary>
internal static unsafe class SelfTest
{
    [StructLayout(LayoutKind.Sequential)]
    private struct XINPUT_GAMEPAD
    {
        public ushort wButtons;
        public byte bLeftTrigger;
        public byte bRightTrigger;
        public short sThumbLX;
        public short sThumbLY;
        public short sThumbRX;
        public short sThumbRY;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct XINPUT_STATE
    {
        public uint dwPacketNumber;
        public XINPUT_GAMEPAD Gamepad;
    }

    [DllImport("xinput1_4.dll", ExactSpelling = true)]
    private static extern uint XInputGetState(uint dwUserIndex, out XINPUT_STATE pState);

    [DllImport("user32.dll", ExactSpelling = true)]
    private static extern void keybd_event(byte bVk, byte bScan, uint dwFlags, nuint dwExtraInfo);

    [DllImport("user32.dll", ExactSpelling = true)]
    private static extern void mouse_event(uint dwFlags, int dx, int dy, uint dwData, nuint dwExtraInfo);

    private const uint KEYEVENTF_KEYUP = 0x0002;
    private const uint MOUSEEVENTF_MOVE = 0x0001;
    private const byte VK_F24 = 0x87; // harmless key that nothing uses

    public static int Run(string[] args)
    {
        string logPath = args.Skip(1).FirstOrDefault(a => !a.StartsWith("--", StringComparison.Ordinal))
                         ?? Path.Combine(AppContext.BaseDirectory, "selftest.log");
        bool requireDriver = args.Contains("--require-driver", StringComparer.OrdinalIgnoreCase);

        var log = new StringBuilder();
        bool ok = true;
        void Pass(string s) => log.AppendLine("PASS  " + s);
        void Warn(string s) => log.AppendLine("WARN  " + s);
        void Fail(string s) { ok = false; log.AppendLine("FAIL  " + s); }

        Application.SetHighDpiMode(HighDpiMode.PerMonitorV2); // same as the real app (ApplicationConfiguration)
        log.AppendLine($"PadBridge self-test  {DateTime.Now:yyyy-MM-dd HH:mm:ss}  {RuntimeInformation.OSDescription}  {RuntimeInformation.ProcessArchitecture}");

        try
        {
            CheckMapper(Pass, Fail);
            CheckHooks(Pass, Warn, Fail);
            CheckForeground(Pass, Fail);
            CheckMouseMechanics(Pass, Warn, Fail, log);
            CheckEngine(Pass, Fail);
            CheckEngineEndToEnd(Pass, Warn, Fail);
            CheckVirtualPad(requireDriver, Pass, Warn, Fail);
        }
        catch (Exception ex)
        {
            Fail("unexpected exception: " + ex);
        }

        log.AppendLine(ok ? "RESULT: PASS" : "RESULT: FAIL");
        try { File.WriteAllText(logPath, log.ToString(), Encoding.UTF8); } catch { /* nothing else we can do */ }
        return ok ? 0 : 1;
    }

    private static void CheckMapper(Action<string> pass, Action<string> fail)
    {
        var mapper = new InputMapper(AppConfig.CreateDefault());
        KeyCodes.TryParse("W", out int w);
        KeyCodes.TryParse("Space", out int space);
        mapper.OnInput(w, true);
        mapper.OnInput(space, true);
        var s = mapper.Compute(0, 0, 0);
        if (s.LeftY == 32767 && (s.Buttons & PadButtons.A) != 0)
            pass("mapper: W -> left stick up, Space -> A");
        else
            fail($"mapper: unexpected state {s}");
    }

    private static void CheckHooks(Action<string> pass, Action<string> warn, Action<string> fail)
    {
        int keys = 0, mouse = 0;
        using var hook = new InputHook(
            (vk, down, injected) => { if (vk == VK_F24) Interlocked.Increment(ref keys); return false; },
            (msg, x, y, high, injected) => { if (msg == Native.WM_MOUSEMOVE) Interlocked.Increment(ref mouse); return false; });

        if (!hook.Start(out var error))
        {
            fail("hooks: " + error);
            return;
        }
        pass("hooks: keyboard + mouse low-level hooks installed");

        keybd_event(VK_F24, 0, 0, 0);
        keybd_event(VK_F24, 0, KEYEVENTF_KEYUP, 0);
        mouse_event(MOUSEEVENTF_MOVE, 1, 0, 0, 0);
        mouse_event(MOUSEEVENTF_MOVE, -1, 0, 0, 0);

        var sw = Stopwatch.StartNew();
        while ((Volatile.Read(ref keys) < 2 || Volatile.Read(ref mouse) < 2) && sw.ElapsedMilliseconds < 2000)
            Thread.Sleep(10);

        if (keys >= 2 && mouse >= 2)
            pass($"hooks: callbacks received synthetic input (keys={keys}, mouse moves={mouse})");
        else
            warn($"hooks: few callbacks for synthetic input (keys={keys}, mouse moves={mouse}); normal on a desktop-less session");

        if (hook.LastCallbackError != null)
            fail("hooks: callback error " + hook.LastCallbackError);
    }

    /// <summary>Message-only window that counts raw mouse input (WM_INPUT), even in the background.</summary>
    private sealed unsafe class RawMouseWindow : NativeWindow, IDisposable
    {
        [StructLayout(LayoutKind.Sequential)]
        private struct RAWINPUTDEVICE { public ushort usUsagePage; public ushort usUsage; public uint dwFlags; public nint hwndTarget; }

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool RegisterRawInputDevices(RAWINPUTDEVICE[] devices, uint count, uint size);

        [DllImport("user32.dll")]
        private static extern uint GetRawInputData(nint hRawInput, uint command, byte* data, ref uint size, uint headerSize);

        private const int WM_INPUT = 0x00FF;
        private const uint RIDEV_INPUTSINK = 0x00000100;
        private const uint RID_INPUT = 0x10000003;

        public int Count;
        public int SumX;
        public int SumY;
        public bool Registered;

        public RawMouseWindow()
        {
            CreateHandle(new CreateParams { Parent = new nint(-3) }); // HWND_MESSAGE
            var dev = new[] { new RAWINPUTDEVICE { usUsagePage = 0x01, usUsage = 0x02, dwFlags = RIDEV_INPUTSINK, hwndTarget = Handle } };
            Registered = RegisterRawInputDevices(dev, 1, (uint)Marshal.SizeOf<RAWINPUTDEVICE>());
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == WM_INPUT)
            {
                uint headerSize = (uint)(8 + 2 * IntPtr.Size);
                uint size = 0;
                GetRawInputData(m.LParam, RID_INPUT, null, ref size, headerSize);
                if (size > 0 && size <= 256)
                {
                    byte* buf = stackalloc byte[256];
                    if (GetRawInputData(m.LParam, RID_INPUT, buf, ref size, headerSize) == size && *(uint*)buf == 0 /* RIM_TYPEMOUSE */)
                    {
                        Count++;
                        SumX += *(int*)(buf + headerSize + 12);
                        SumY += *(int*)(buf + headerSize + 16);
                    }
                }
            }
            base.WndProc(ref m);
        }

        public void Dispose() => DestroyHandle();
    }

    private static void Pump(int ms)
    {
        var sw = Stopwatch.StartNew();
        while (sw.ElapsedMilliseconds < ms)
        {
            Application.DoEvents();
            Thread.Sleep(5);
        }
    }

    /// <summary>
    /// Verifies the trick PadBridge relies on: inside a WH_MOUSE_LL hook, (pt - GetCursorPos()) is the movement,
    /// and swallowing the event freezes the cursor. Also records (INFO) whether raw input still arrives while
    /// the hook swallows moves, and what a 1-pixel ClipCursor does to pt.
    /// </summary>
    private static void CheckMouseMechanics(Action<string> pass, Action<string> warn, Action<string> fail, StringBuilder log)
    {
        int block = 0, events = 0, sumDx = 0, sumDy = 0;
        using var hook = new InputHook(
            (vk, down, injected) => false,
            (msg, x, y, high, injected) =>
            {
                if (msg != Native.WM_MOUSEMOVE) return false;
                if (Volatile.Read(ref block) == 0) return false;
                Native.GetCursorPos(out var cur);
                Interlocked.Increment(ref events);
                Interlocked.Add(ref sumDx, x - cur.X);
                Interlocked.Add(ref sumDy, y - cur.Y);
                return true;
            });
        if (!hook.Start(out var err)) { fail("mouse: hook " + err); return; }

        using var raw = new RawMouseWindow();
        log.AppendLine($"INFO  raw input registered: {raw.Registered}");

        // Park the cursor in the middle of the primary screen.
        var screen = Screen.PrimaryScreen!.Bounds;
        Native.SetCursorPos(screen.Left + screen.Width / 2, screen.Top + screen.Height / 2);
        Pump(100);

        // A. Not blocked: cursor should move, raw input should arrive.
        Native.GetCursorPos(out var a0);
        raw.Count = raw.SumX = raw.SumY = 0;
        mouse_event(MOUSEEVENTF_MOVE, 40, 0, 0, 0);
        Pump(250);
        Native.GetCursorPos(out var a1);
        log.AppendLine($"INFO  unblocked move(40,0): cursor moved by ({a1.X - a0.X},{a1.Y - a0.Y}), raw events={raw.Count} sum=({raw.SumX},{raw.SumY})");

        // B. Blocked: the hook must see the movement and the cursor must stay put.
        Volatile.Write(ref block, 1);
        Native.GetCursorPos(out var b0);
        raw.Count = raw.SumX = raw.SumY = 0;
        mouse_event(MOUSEEVENTF_MOVE, 40, 0, 0, 0);
        mouse_event(MOUSEEVENTF_MOVE, 0, 30, 0, 0);
        Pump(250);
        Native.GetCursorPos(out var b1);
        log.AppendLine($"INFO  blocked moves (40,0)+(0,30): hook events={events} delta=({sumDx},{sumDy}), cursor moved by ({b1.X - b0.X},{b1.Y - b0.Y}), raw events={raw.Count} sum=({raw.SumX},{raw.SumY})");
        if (events >= 2 && sumDx > 0 && sumDy > 0 && b1.X == b0.X && b1.Y == b0.Y)
            pass($"mouse: hook measures movement ({sumDx},{sumDy}) and freezes the cursor");
        else if (events == 0)
            warn("mouse: hook saw no injected moves (desktop-less session?)");
        else
            fail($"mouse: blocked-move measurement wrong: events={events} delta=({sumDx},{sumDy}) cursorMoved=({b1.X - b0.X},{b1.Y - b0.Y})");

        // C. With a 1-pixel clip (what a game might do in mouse-look mode).
        Interlocked.Exchange(ref events, 0); Interlocked.Exchange(ref sumDx, 0); Interlocked.Exchange(ref sumDy, 0);
        Native.GetCursorPos(out var c0);
        var clip = new Native.RECT { Left = c0.X, Top = c0.Y, Right = c0.X + 1, Bottom = c0.Y + 1 };
        bool clipped;
        unsafe { clipped = ClipCursorRect(&clip); }
        mouse_event(MOUSEEVENTF_MOVE, 40, 0, 0, 0);
        Pump(250);
        Native.ClipCursor(0);
        log.AppendLine($"INFO  1px clip (set={clipped}) + blocked move(40,0): hook events={events} delta=({sumDx},{sumDy})");

        Volatile.Write(ref block, 0);
    }

    [DllImport("user32.dll", EntryPoint = "ClipCursor")]
    private static extern unsafe bool ClipCursorRect(Native.RECT* rect);

    /// <summary>
    /// Runs the real Engine with emulation on (any window counts as the game) and synthetic input accepted:
    /// W must push the left stick up, mouse movement must move the right stick while the cursor stays frozen,
    /// and turning emulation off must give the mouse back.
    /// </summary>
    private static void CheckEngineEndToEnd(Action<string> pass, Action<string> warn, Action<string> fail)
    {
        string dir = Path.Combine(Path.GetTempPath(), "PadBridge-selftest-e2e-" + Environment.ProcessId);
        Directory.CreateDirectory(dir);
        try
        {
            using var engine = new Engine(Path.Combine(dir, "config.json"));
            engine.AcceptInjectedInput = true;
            engine.Start();
            engine.Enabled = true;

            var sw = Stopwatch.StartNew();
            while (!engine.Snapshot().MouseCaptured && sw.ElapsedMilliseconds < 2000)
                Pump(20);
            var snap = engine.Snapshot();
            if (!snap.Active || !snap.MouseCaptured)
            {
                warn($"engine e2e: not active (foreground='{snap.ForegroundProcess}', active={snap.Active}, captured={snap.MouseCaptured}); skipped");
                return;
            }

            if (!string.IsNullOrEmpty(snap.LockedProcess))
                pass($"engine e2e: locked onto the focused window '{snap.LockedProcess}'");
            else
                fail("engine e2e: active without a locked game window");

            // Keyboard: W -> left stick up
            keybd_event(0x57, 0, 0, 0);
            Pump(100);
            short ly = engine.Snapshot().State.LeftY;
            keybd_event(0x57, 0, KEYEVENTF_KEYUP, 0);
            Pump(100);
            short lyAfter = engine.Snapshot().State.LeftY;
            if (ly == 32767 && lyAfter == 0) pass("engine e2e: W pushes the left stick up and releases");
            else fail($"engine e2e: W gave LeftY={ly}, after release {lyAfter}");

            // Mouse: moves -> right stick, cursor frozen
            Native.GetCursorPos(out var p0);
            short maxRx = 0, minRy = 0;
            for (int i = 0; i < 20; i++)
            {
                mouse_event(MOUSEEVENTF_MOVE, 15, 10, 0, 0);
                Pump(8);
                var st = engine.Snapshot().State;
                maxRx = Math.Max(maxRx, st.RightX);
                minRy = Math.Min(minRy, st.RightY);
            }
            Native.GetCursorPos(out var p1);
            Pump(200);
            var rest = engine.Snapshot().State;
            if (maxRx > 3000 && minRy < -3000 && p0.X == p1.X && p0.Y == p1.Y && rest.RightX == 0 && rest.RightY == 0)
                pass($"engine e2e: mouse moves the right stick (max RX={maxRx}, min RY={minRy}), cursor frozen, stick recenters");
            else
                fail($"engine e2e: mouse -> stick wrong: maxRX={maxRx} minRY={minRy} cursorMoved=({p1.X - p0.X},{p1.Y - p0.Y}) rest=({rest.RightX},{rest.RightY})");

            // Holding Left Alt must free the mouse; releasing it must capture again.
            keybd_event(0xA4, 0, 0, 0);
            sw.Restart();
            while (engine.Snapshot().MouseCaptured && sw.ElapsedMilliseconds < 1000)
                Pump(10);
            Native.GetCursorPos(out var h0);
            mouse_event(MOUSEEVENTF_MOVE, 25, 0, 0, 0);
            Pump(150);
            Native.GetCursorPos(out var h1);
            var pausedSnap = engine.Snapshot();
            keybd_event(0xA4, 0, KEYEVENTF_KEYUP, 0);
            sw.Restart();
            while (!engine.Snapshot().MouseCaptured && sw.ElapsedMilliseconds < 1000)
                Pump(10);
            bool recaptured = engine.Snapshot().MouseCaptured;
            if (pausedSnap.Paused && !pausedSnap.MouseCaptured && h1.X != h0.X && recaptured)
                pass("engine e2e: holding Left Alt frees the mouse, releasing it captures again");
            else
                fail($"engine e2e: hold-Alt pause wrong: paused={pausedSnap.Paused} captured={pausedSnap.MouseCaptured} cursorMoved={h1.X - h0.X} recaptured={recaptured}");

            // Turning emulation off must free the mouse.
            engine.Enabled = false;
            sw.Restart();
            while (engine.Snapshot().MouseCaptured && sw.ElapsedMilliseconds < 1000)
                Pump(20);
            Native.GetCursorPos(out var q0);
            mouse_event(MOUSEEVENTF_MOVE, 25, 0, 0, 0);
            Pump(150);
            Native.GetCursorPos(out var q1);
            if (q1.X != q0.X) pass("engine e2e: after turning off, the cursor moves again");
            else fail("engine e2e: cursor still frozen after turning emulation off");
        }
        finally
        {
            try { Directory.Delete(dir, recursive: true); } catch { /* ignore */ }
        }
    }

    private static void CheckForeground(Action<string> pass, Action<string> fail)
    {
        try
        {
            var fg = new ForegroundTracker().Query();
            pass($"foreground: hwnd=0x{fg.Hwnd:X} pid={fg.ProcessId} name='{fg.ProcessName}'");
        }
        catch (Exception ex)
        {
            fail("foreground: " + ex.Message);
        }
    }

    private static void CheckEngine(Action<string> pass, Action<string> fail)
    {
        string dir = Path.Combine(Path.GetTempPath(), "PadBridge-selftest-" + Environment.ProcessId);
        Directory.CreateDirectory(dir);
        string cfg = Path.Combine(dir, "config.json");
        try
        {
            using (var engine = new Engine(cfg))
            {
                engine.Start();
                Thread.Sleep(500);
                var snap = engine.Snapshot();
                if (!File.Exists(cfg))
                    fail("engine: default config.json was not written");
                else if (snap.Enabled)
                    fail("engine: should start disabled with the default config");
                else
                    pass($"engine: started (controller={snap.Controller}, foreground='{snap.ForegroundProcess}', error='{snap.LastError}')");
            }
            pass("engine: disposed cleanly");
        }
        finally
        {
            try { Directory.Delete(dir, recursive: true); } catch { /* ignore */ }
        }
    }

    /// <summary>Diagnostic only: tells apart "bus broken" from "Xbox 360 child device has no driver" (e.g. Windows Server).</summary>
    private static (bool Ds4Ok, bool IsServer, string Message) ProbeDualShock4()
    {
        string os = "";
        try
        {
            using var key = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion");
            os = $"{key?.GetValue("ProductName")} build {key?.GetValue("CurrentBuild")}";
        }
        catch { /* ignore */ }

        try
        {
            using var client = new Nefarius.ViGEm.Client.ViGEmClient();
            var ds4 = client.CreateDualShock4Controller();
            ds4.Connect();
            Thread.Sleep(200);
            ds4.Disconnect();
            return (true, IsServer(os), $"diagnostic: DualShock 4 target connects fine, so the ViGEmBus driver works; the Xbox 360 target failed. OS: {os}");
        }
        catch (Exception ex)
        {
            return (false, IsServer(os), $"diagnostic: DualShock 4 target also failed ({ex.GetType().Name}: {ex.Message}). OS: {os}");
        }
    }

    private static bool IsServer(string productName) => productName.Contains("Server", StringComparison.OrdinalIgnoreCase);

    private static void CheckVirtualPad(bool requireDriver, Action<string> pass, Action<string> warn, Action<string> fail)
    {
        using var pad = new VirtualPad();
        pad.Connect();
        if (pad.Status != ControllerStatus.Connected)
        {
            string msg = $"virtual pad: status {pad.Status}: {pad.LastError}";
            if (pad.LastException != null)
                msg += Environment.NewLine + "      " + pad.LastException.ToString().Replace(Environment.NewLine, Environment.NewLine + "      ");
            if (pad.Status == ControllerStatus.DriverMissing)
            {
                if (requireDriver) fail(msg);
                else warn(msg + " (driver not installed, skipped)");
                return;
            }

            var (ds4Ok, isServer, diag) = ProbeDualShock4();
            msg += Environment.NewLine + "      " + diag;
            // Windows Server ships without the Xbox 360 (XUSB) driver, so the X360 child device can't start there.
            // Desktop Windows 10/11 has it built in. If the bus itself works (DS4 target OK), that's not our bug.
            if (ds4Ok && isServer)
                warn(msg + Environment.NewLine + "      (Windows Server has no Xbox 360 controller driver; desktop Windows 10/11 does. Not a PadBridge failure.)");
            else
                fail(msg);
            return;
        }
        pass("virtual pad: Xbox 360 controller plugged in");

        var expected = new GamepadState(PadButtons.A | PadButtons.DPadUp, 0, 200, 12345, -23456, 32767, -32768);
        if (!pad.Submit(expected))
        {
            fail("virtual pad: submit failed: " + pad.LastError);
            return;
        }

        var sw = Stopwatch.StartNew();
        string lastSeen = "";
        while (sw.ElapsedMilliseconds < 3000)
        {
            string seen = "";
            for (uint i = 0; i < 4; i++)
            {
                if (XInputGetState(i, out var st) != 0)
                    continue;
                var g = st.Gamepad;
                seen += $" [slot {i}: buttons=0x{g.wButtons:X4} RT={g.bRightTrigger} LX={g.sThumbLX} LY={g.sThumbLY} RX={g.sThumbRX} RY={g.sThumbRY}]";
                if (g.wButtons == (ushort)expected.Buttons && g.bRightTrigger == expected.RightTrigger &&
                    g.sThumbLX == expected.LeftX && g.sThumbLY == expected.LeftY &&
                    g.sThumbRX == expected.RightX && g.sThumbRY == expected.RightY)
                {
                    pass($"virtual pad: XInput slot {i} reads back the exact report");
                    return;
                }
            }
            lastSeen = seen.Length > 0 ? seen : " (no XInput controller found)";
            Thread.Sleep(50);
        }
        fail("virtual pad: XInput did not show the report." + lastSeen);
    }
}
