using System.Text;

namespace PadBridge;

internal static class Program
{
    private const string MutexName = @"Local\PadBridge.SingleInstance";
    private const string ShowEventName = @"Local\PadBridge.ShowWindow";

    /// <summary>Full path of config.json (next to the exe if writable, else %APPDATA%\PadBridge).</summary>
    public static string ConfigPath { get; private set; } = "";

    /// <summary>Error log written next to the config file.</summary>
    public static string LogPath { get; private set; } = "";

    /// <summary>The running engine, so crash handlers can release the controller and unhook.</summary>
    internal static Engine? CurrentEngine { get; set; }

    [STAThread]
    private static void Main(string[] args)
    {
        if (args.Length > 0 && string.Equals(args[0], "--selftest", StringComparison.OrdinalIgnoreCase))
        {
            Environment.ExitCode = SelfTest.Run(args);
            return;
        }

        using var mutex = new Mutex(initiallyOwned: true, MutexName, out bool createdNew);
        if (!createdNew)
        {
            // Ask the running copy to show its window, then tell the user.
            try
            {
                using var showEvent = EventWaitHandle.OpenExisting(ShowEventName);
                showEvent.Set();
            }
            catch (Exception)
            {
                // The first instance may still be starting; the message below is enough.
            }

            MessageBox.Show(
                "PadBridge đang chạy rồi.\n\nHãy tìm biểu tượng tay cầm ở khay hệ thống (góc dưới bên phải màn hình).",
                "PadBridge", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        ConfigPath = ResolveConfigPath();
        LogPath = Path.Combine(Path.GetDirectoryName(ConfigPath)!, "PadBridge-error.log");

        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
        Application.ThreadException += (_, e) => ReportCrash(e.Exception, fatal: false);
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
            ReportCrash(e.ExceptionObject as Exception ?? new Exception(e.ExceptionObject?.ToString()), fatal: true);

        ApplicationConfiguration.Initialize();

        using var showWindowEvent = new EventWaitHandle(false, EventResetMode.AutoReset, ShowEventName);
        using var form = new MainForm(ConfigPath, showWindowEvent);
        Application.ApplicationExit += (_, _) => DisposeEngine();
        Application.Run(form);
        DisposeEngine();
    }

    private static void DisposeEngine()
    {
        try
        {
            CurrentEngine?.Dispose();
        }
        catch (Exception)
        {
            // Best effort on exit.
        }
    }

    /// <summary>config.json next to PadBridge.exe when that folder is writable (portable use), else %APPDATA%\PadBridge.</summary>
    private static string ResolveConfigPath()
    {
        string exeDir = AppContext.BaseDirectory;
        if (IsWritable(exeDir))
            return Path.Combine(exeDir, "config.json");

        string appData = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "PadBridge");
        Directory.CreateDirectory(appData);
        return Path.Combine(appData, "config.json");
    }

    private static bool IsWritable(string dir)
    {
        try
        {
            string probe = Path.Combine(dir, $".padbridge-write-test-{Environment.ProcessId}.tmp");
            File.WriteAllText(probe, "x");
            File.Delete(probe);
            return true;
        }
        catch (Exception)
        {
            return false;
        }
    }

    internal static void WriteLog(Exception ex)
    {
        try
        {
            var sb = new StringBuilder();
            sb.AppendLine($"==== {DateTime.Now:yyyy-MM-dd HH:mm:ss} ====");
            sb.AppendLine(ex.ToString());
            sb.AppendLine();
            File.AppendAllText(LogPath, sb.ToString(), Encoding.UTF8);
        }
        catch (Exception)
        {
            // Nothing else we can do.
        }
    }

    private static void ReportCrash(Exception ex, bool fatal)
    {
        WriteLog(ex);
        if (fatal)
            DisposeEngine(); // release buttons and unhook before the process dies

        string text = (fatal
                ? "PadBridge gặp lỗi nghiêm trọng và sẽ đóng lại.\n\n"
                : "PadBridge gặp lỗi không mong muốn.\n\n")
            + ex.Message
            + $"\n\nChi tiết đã được ghi vào:\n{LogPath}";
        try
        {
            MessageBox.Show(text, "PadBridge - Lỗi", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        catch (Exception)
        {
            // UI may be unusable during a fatal crash.
        }
    }
}
