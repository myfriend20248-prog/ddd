using System.Runtime.InteropServices;

namespace PadBridge;

/// <summary>
/// Global low-level keyboard + mouse hooks running on a dedicated thread with its own message loop
/// (LL hook callbacks are delivered to the installing thread, so it must pump messages and never block).
/// Callbacks return true to swallow the event, false to pass it on.
/// </summary>
internal sealed unsafe class InputHook : IDisposable
{
    /// <param name="vk">Virtual-key code (left/right modifiers are distinct).</param>
    /// <param name="down">true = key down (including auto-repeat), false = key up.</param>
    /// <param name="injected">Event was synthesized by software (SendInput etc.).</param>
    public delegate bool KeyboardCallback(int vk, bool down, bool injected);

    /// <param name="message">WM_MOUSEMOVE, WM_LBUTTONDOWN, ... WM_MOUSEWHEEL, WM_XBUTTONDOWN, ...</param>
    /// <param name="x">MSLLHOOKSTRUCT.pt.x: where the cursor would move to (screen coordinates).</param>
    /// <param name="y">MSLLHOOKSTRUCT.pt.y.</param>
    /// <param name="mouseDataHigh">Signed high word of mouseData: wheel delta or XBUTTON id.</param>
    /// <param name="injected">Event was synthesized by software.</param>
    public delegate bool MouseCallback(int message, int x, int y, int mouseDataHigh, bool injected);

    private readonly KeyboardCallback _onKey;
    private readonly MouseCallback _onMouse;

    // Kept in fields so the GC never collects the delegates while Windows holds the function pointers.
    private readonly Native.LowLevelHookProc _keyboardProc;
    private readonly Native.LowLevelHookProc _mouseProc;

    private readonly ManualResetEventSlim _ready = new(false);
    private Thread? _thread;
    private volatile uint _threadId;
    private nint _keyboardHook;
    private nint _mouseHook;
    private string? _startError;
    private int _disposed;

    /// <summary>Message of the last exception thrown by a callback (the event was passed through).</summary>
    public string? LastCallbackError { get; private set; }

    public InputHook(KeyboardCallback onKey, MouseCallback onMouse)
    {
        _onKey = onKey;
        _onMouse = onMouse;
        _keyboardProc = KeyboardProc;
        _mouseProc = MouseProc;
    }

    /// <summary>Starts the hook thread and waits until both hooks are installed. Returns false with a message on failure.</summary>
    public bool Start(out string? error)
    {
        if (_thread != null)
        {
            error = _startError;
            return error == null;
        }

        _thread = new Thread(ThreadMain)
        {
            IsBackground = true,
            Name = "PadBridge input hook",
            Priority = ThreadPriority.Highest,
        };
        _thread.Start();

        if (!_ready.Wait(TimeSpan.FromSeconds(5)))
            _startError ??= "Hook thread did not start in time.";

        error = _startError;
        return error == null;
    }

    private void ThreadMain()
    {
        try
        {
            _threadId = Native.GetCurrentThreadId();
            // Make sure this thread has a message queue before anyone calls PostThreadMessage.
            Native.PeekMessage(out _, 0, 0, 0, Native.PM_NOREMOVE);

            nint hMod = Native.GetModuleHandle(null);
            _keyboardHook = Native.SetWindowsHookEx(Native.WH_KEYBOARD_LL, _keyboardProc, hMod, 0);
            if (_keyboardHook == 0)
            {
                _startError = $"Không cài được hook bàn phím (mã lỗi {Marshal.GetLastWin32Error()}).";
            }
            else
            {
                _mouseHook = Native.SetWindowsHookEx(Native.WH_MOUSE_LL, _mouseProc, hMod, 0);
                if (_mouseHook == 0)
                    _startError = $"Không cài được hook chuột (mã lỗi {Marshal.GetLastWin32Error()}).";
            }
        }
        catch (Exception ex)
        {
            _startError = "Không cài được hook bàn phím/chuột: " + ex.Message;
        }

        _ready.Set();

        try
        {
            if (_startError == null)
            {
                while (true)
                {
                    int r = Native.GetMessage(out Native.MSG msg, 0, 0, 0);
                    if (r == 0 || r == -1)
                        break; // WM_QUIT or error
                    Native.TranslateMessage(in msg);
                    Native.DispatchMessage(in msg);
                }
            }
        }
        catch
        {
            // Never let an exception kill the process from the hook thread.
        }
        finally
        {
            if (_mouseHook != 0)
            {
                Native.UnhookWindowsHookEx(_mouseHook);
                _mouseHook = 0;
            }
            if (_keyboardHook != 0)
            {
                Native.UnhookWindowsHookEx(_keyboardHook);
                _keyboardHook = 0;
            }
        }
    }

    private nint KeyboardProc(int nCode, nint wParam, nint lParam)
    {
        if (nCode == Native.HC_ACTION)
        {
            try
            {
                var k = (Native.KBDLLHOOKSTRUCT*)lParam;
                uint flags = k->flags;
                bool down = (flags & Native.LLKHF_UP) == 0;
                bool injected = (flags & Native.LLKHF_INJECTED) != 0;
                if (_onKey((int)k->vkCode, down, injected))
                    return 1;
            }
            catch (Exception ex)
            {
                LastCallbackError = ex.Message;
            }
        }
        return Native.CallNextHookEx(_keyboardHook, nCode, wParam, lParam);
    }

    private nint MouseProc(int nCode, nint wParam, nint lParam)
    {
        if (nCode == Native.HC_ACTION)
        {
            try
            {
                var m = (Native.MSLLHOOKSTRUCT*)lParam;
                bool injected = (m->flags & Native.LLMHF_INJECTED) != 0;
                int high = (short)(m->mouseData >> 16);
                if (_onMouse((int)wParam, m->pt.X, m->pt.Y, high, injected))
                    return 1;
            }
            catch (Exception ex)
            {
                LastCallbackError = ex.Message;
            }
        }
        return Native.CallNextHookEx(_mouseHook, nCode, wParam, lParam);
    }

    /// <summary>Stops the message loop (hooks are removed on the hook thread). Idempotent.</summary>
    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
            return;

        var thread = _thread;
        if (thread == null)
            return;

        uint id = _threadId;
        if (id != 0)
        {
            // Retry briefly in case the queue is not created yet.
            for (int i = 0; i < 20 && !Native.PostThreadMessage(id, Native.WM_QUIT, 0, 0); i++)
                Thread.Sleep(10);
        }
        thread.Join(TimeSpan.FromSeconds(2));
        // _ready is intentionally not disposed: a late hook thread may still call Set() on it.
    }
}
