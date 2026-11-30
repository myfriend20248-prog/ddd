namespace PadBridge;

/// <summary>Finds the foreground window and the file name of its process. Not thread-safe (output thread only).</summary>
internal sealed unsafe class ForegroundTracker
{
    public readonly record struct Info(nint Hwnd, uint ProcessId, string ProcessName, bool IsOwnProcess);

    private readonly uint _ownPid = (uint)Environment.ProcessId;
    private uint _cachedPid;
    private string _cachedName = "";
    private Info _last = new(0, 0, "", false);

    /// <summary>
    /// Current foreground window. While Windows reports no foreground window (e.g. mid Alt+Tab) the previous
    /// result is returned so the emulation does not flicker off and on.
    /// </summary>
    public Info Query()
    {
        nint hwnd = Native.GetForegroundWindow();
        if (hwnd == 0)
            return _last;

        Native.GetWindowThreadProcessId(hwnd, out uint pid);
        if (pid == 0)
            return _last;

        string name;
        if (pid == _cachedPid)
        {
            name = _cachedName;
        }
        else
        {
            name = pid == _ownPid ? "PadBridge.exe" : GetProcessFileName(pid);
            _cachedPid = pid;
            _cachedName = name;
        }

        _last = new Info(hwnd, pid, name, pid == _ownPid);
        return _last;
    }

    /// <summary>File name (e.g. "RobloxPlayerBeta.exe") or "" when the process cannot be queried.</summary>
    private static string GetProcessFileName(uint pid)
    {
        nint h = Native.OpenProcess(Native.PROCESS_QUERY_LIMITED_INFORMATION, false, pid);
        if (h == 0)
            return "";
        try
        {
            const int Capacity = 1024;
            char* buffer = stackalloc char[Capacity];
            uint size = Capacity;
            if (!Native.QueryFullProcessImageName(h, 0, buffer, ref size) || size == 0)
                return "";
            var path = new string(buffer, 0, (int)Math.Min(size, Capacity));
            return Path.GetFileName(path);
        }
        catch
        {
            return "";
        }
        finally
        {
            Native.CloseHandle(h);
        }
    }
}
