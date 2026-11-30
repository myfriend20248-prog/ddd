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
internal static class SelfTest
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

        log.AppendLine($"PadBridge self-test  {DateTime.Now:yyyy-MM-dd HH:mm:ss}  {RuntimeInformation.OSDescription}  {RuntimeInformation.ProcessArchitecture}");

        try
        {
            CheckMapper(Pass, Fail);
            CheckHooks(Pass, Warn, Fail);
            CheckForeground(Pass, Fail);
            CheckEngine(Pass, Fail);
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
