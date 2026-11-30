using System.Text.Json;
using System.Text.Json.Serialization;

namespace PadBridge.Core;

/// <summary>Mouse-to-right-stick settings.</summary>
public sealed class MouseSettings
{
    /// <summary>Move the right stick with the mouse while emulation is active.</summary>
    public bool Enabled { get; set; } = true;
    /// <summary>Multiplier on mouse speed. 1.0 = full deflection at FullSpeedCountsPerSecond.</summary>
    public double Sensitivity { get; set; } = 1.0;
    /// <summary>Mouse speed (pixels/second after Windows ballistics) that gives full stick deflection at Sensitivity 1.0.</summary>
    public double FullSpeedCountsPerSecond { get; set; } = 2500;
    /// <summary>0..0.9. Any non-zero movement starts at this deflection, to jump past the game's inner deadzone.</summary>
    public double AntiDeadzone { get; set; } = 0.20;
    /// <summary>Response exponent applied to the 0..1 magnitude before anti-deadzone. 1 = linear, &gt;1 = finer slow aim.</summary>
    public double Curve { get; set; } = 1.0;
    /// <summary>Speed is averaged over this window (ms). Larger = smoother, more latency. 0 = no smoothing (one tick).</summary>
    public int SmoothingMs { get; set; } = 30;
    public bool InvertY { get; set; } = false;
    public bool InvertX { get; set; } = false;
}

public sealed class AppConfig
{
    /// <summary>Key/mouse-button name (see KeyCodes) -> target name (see PadTargets). Several keys may share a target.</summary>
    public Dictionary<string, string> Bindings { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    /// <summary>Key that turns emulation on/off (works in any window). Consumed by PadBridge: never bound, never seen by the game.</summary>
    public string ToggleKey { get; set; } = "F8";
    /// <summary>Key that turns mouse capture (mouse -> right stick and mouse buttons -> controller) on/off while emulation stays on. Consumed like ToggleKey.</summary>
    public string MouseToggleKey { get; set; } = "F7";
    /// <summary>
    /// While this key is held PadBridge steps aside: keys go straight to Windows and the mouse is free
    /// (Alt+Tab, clicking a menu...). The Windows keys always do this too. Never bound. "" = only the Windows keys.
    /// </summary>
    public string HoldToPauseKey { get; set; } = "LAlt";
    /// <summary>Left stick scale while a LeftStickWalk key is held. 0.1..1.</summary>
    public double WalkScale { get; set; } = 0.5;
    /// <summary>Hide mapped keys / mouse buttons / mouse movement from games while active, so they only see the controller.</summary>
    public bool BlockMappedInput { get; set; } = true;
    /// <summary>Process names (e.g. "RobloxPlayerBeta.exe") where emulation is active. Empty = any window except PadBridge itself.</summary>
    public List<string> TargetProcesses { get; set; } = new();
    /// <summary>Start with emulation turned on.</summary>
    public bool StartEnabled { get; set; } = false;
    /// <summary>Controller report rate, 60..1000.</summary>
    public int TickRateHz { get; set; } = 250;
    public MouseSettings Mouse { get; set; } = new();

    /// <summary>
    /// Default layout (Roblox-friendly): W/A/S/D=left stick, LCtrl=Walk, Space=A, C=B, E=X, R=Y, Q=LB, F=RB,
    /// MouseRight=LT, MouseLeft=RT, LShift=LS, V=RS, MouseMiddle=RS, Tab=Back, Enter=Start,
    /// Up/Down/Left/Right arrows=D-pad, 1=DPadLeft, 2=DPadUp, 3=DPadRight, 4=DPadDown, WheelUp=RB, WheelDown=LB.
    /// </summary>
    public static AppConfig CreateDefault() => new()
    {
        Bindings = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["W"] = "LeftStickUp",
            ["S"] = "LeftStickDown",
            ["A"] = "LeftStickLeft",
            ["D"] = "LeftStickRight",
            ["LCtrl"] = "LeftStickWalk",
            ["Space"] = "A",
            ["C"] = "B",
            ["E"] = "X",
            ["R"] = "Y",
            ["Q"] = "LB",
            ["F"] = "RB",
            ["MouseRight"] = "LT",
            ["MouseLeft"] = "RT",
            ["LShift"] = "LS",
            ["V"] = "RS",
            ["MouseMiddle"] = "RS",
            ["Tab"] = "Back",
            ["Enter"] = "Start",
            ["Up"] = "DPadUp",
            ["Down"] = "DPadDown",
            ["Left"] = "DPadLeft",
            ["Right"] = "DPadRight",
            ["1"] = "DPadLeft",
            ["2"] = "DPadUp",
            ["3"] = "DPadRight",
            ["4"] = "DPadDown",
            ["WheelUp"] = "RB",
            ["WheelDown"] = "LB",
        },
    };

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DictionaryKeyPolicy = null,
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        WriteIndented = true,
        // Keep Vietnamese / symbol characters readable in the file instead of \uXXXX escapes.
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    /// <summary>
    /// Loads JSON (camelCase, comments and trailing commas allowed). If the file does not exist, writes the default
    /// config there and returns it. Throws ConfigException (with a user-readable message) on malformed JSON.
    /// Numeric settings are clamped to their documented ranges.
    /// </summary>
    public static AppConfig Load(string path)
    {
        if (!File.Exists(path))
        {
            var def = CreateDefault();
            def.Save(path);
            return def;
        }

        string json;
        try
        {
            json = File.ReadAllText(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new ConfigException($"Không đọc được file cấu hình '{path}': {ex.Message}", ex);
        }

        return Parse(json);
    }

    /// <summary>Parses config JSON text (same rules as Load). Throws ConfigException on malformed JSON.</summary>
    public static AppConfig Parse(string json)
    {
        AppConfig? cfg;
        try
        {
            cfg = JsonSerializer.Deserialize<AppConfig>(json, JsonOptions);
        }
        catch (JsonException ex)
        {
            var where = ex.LineNumber is long line ? $" (dòng {line + 1})" : "";
            throw new ConfigException($"File cấu hình bị lỗi cú pháp JSON{where}: {ex.Message}", ex);
        }

        if (cfg is null)
            throw new ConfigException("File cấu hình rỗng hoặc không hợp lệ.");

        cfg.Normalize();
        return cfg;
    }

    /// <summary>Fixes nulls, rebuilds Bindings as case-insensitive and clamps numeric settings to their ranges.</summary>
    public void Normalize()
    {
        var bindings = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (Bindings is not null)
        {
            foreach (var (key, value) in Bindings)
            {
                if (string.IsNullOrWhiteSpace(key)) continue;
                bindings[key.Trim()] = value?.Trim() ?? "";
            }
        }
        Bindings = bindings;

        ToggleKey = string.IsNullOrWhiteSpace(ToggleKey) ? "F8" : ToggleKey.Trim();
        MouseToggleKey = string.IsNullOrWhiteSpace(MouseToggleKey) ? "F7" : MouseToggleKey.Trim();
        HoldToPauseKey = HoldToPauseKey?.Trim() ?? "LAlt";
        TargetProcesses = (TargetProcesses ?? new List<string>())
            .Where(p => !string.IsNullOrWhiteSpace(p))
            .Select(p => p.Trim())
            .ToList();
        Mouse ??= new MouseSettings();

        WalkScale = ClampFinite(WalkScale, 0.1, 1.0, 0.5);
        TickRateHz = Math.Clamp(TickRateHz, 60, 1000);
        Mouse.Sensitivity = ClampFinite(Mouse.Sensitivity, 0.05, 20, 1.0);
        Mouse.FullSpeedCountsPerSecond = ClampFinite(Mouse.FullSpeedCountsPerSecond, 100, 50000, 2500);
        Mouse.AntiDeadzone = ClampFinite(Mouse.AntiDeadzone, 0, 0.9, 0.20);
        Mouse.Curve = ClampFinite(Mouse.Curve, 0.2, 5, 1.0);
        Mouse.SmoothingMs = Math.Clamp(Mouse.SmoothingMs, 0, 200);
    }

    private static double ClampFinite(double value, double min, double max, double fallback) =>
        double.IsFinite(value) ? Math.Clamp(value, min, max) : fallback;

    /// <summary>Writes indented camelCase JSON.</summary>
    public void Save(string path)
    {
        var dir = Path.GetDirectoryName(Path.GetFullPath(path));
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        var json = JsonSerializer.Serialize(this, JsonOptions);
        // Write to a temp file then move, so a crash mid-write never leaves a half-written config.
        var tmp = path + ".tmp";
        File.WriteAllText(tmp, json + Environment.NewLine);
        File.Move(tmp, path, overwrite: true);
    }

    /// <summary>Problems a user should fix: unknown key names, unknown targets, a toggle key that is also bound, etc. Empty = OK.</summary>
    public IReadOnlyList<string> Validate()
    {
        var problems = new List<string>();

        foreach (var (key, target) in Bindings ?? new Dictionary<string, string>())
        {
            if (!KeyCodes.TryParse(key, out _))
                problems.Add($"Phím không hợp lệ: '{key}'");
            if (!PadTargets.TryParse(target, out _))
                problems.Add($"Nút tay cầm không hợp lệ: '{target}' (gán cho phím '{key}')");
        }

        var toggleOk = KeyCodes.TryParse(ToggleKey, out var toggleCode);
        var mouseToggleOk = KeyCodes.TryParse(MouseToggleKey, out var mouseToggleCode);
        if (!toggleOk)
            problems.Add($"Phím bật/tắt (toggleKey) không hợp lệ: '{ToggleKey}'");
        if (!mouseToggleOk)
            problems.Add($"Phím bật/tắt chuột (mouseToggleKey) không hợp lệ: '{MouseToggleKey}'");
        if (toggleOk && mouseToggleOk && toggleCode == mouseToggleCode)
            problems.Add($"toggleKey và mouseToggleKey không được trùng nhau ('{ToggleKey}')");

        foreach (var key in (Bindings ?? new Dictionary<string, string>()).Keys)
        {
            if (!KeyCodes.TryParse(key, out var code)) continue;
            if (toggleOk && code == toggleCode)
                problems.Add($"Phím '{key}' đang là phím bật/tắt (toggleKey), không thể gán thêm cho tay cầm");
            if (mouseToggleOk && code == mouseToggleCode)
                problems.Add($"Phím '{key}' đang là phím bật/tắt chuột (mouseToggleKey), không thể gán thêm cho tay cầm");
        }

        if (!string.IsNullOrEmpty(HoldToPauseKey))
        {
            if (!KeyCodes.TryParse(HoldToPauseKey, out var pauseCode))
                problems.Add($"Phím tạm dừng (holdToPauseKey) không hợp lệ: '{HoldToPauseKey}'");
            else if (KeyCodes.IsWheel(pauseCode) || KeyCodes.IsMouseButton(pauseCode))
                problems.Add("holdToPauseKey phải là một phím trên bàn phím");
            else if ((toggleOk && pauseCode == toggleCode) || (mouseToggleOk && pauseCode == mouseToggleCode))
                problems.Add($"holdToPauseKey không được trùng với toggleKey/mouseToggleKey ('{HoldToPauseKey}')");
            else
            {
                foreach (var key in (Bindings ?? new Dictionary<string, string>()).Keys)
                {
                    if (KeyCodes.TryParse(key, out var code) && code == pauseCode)
                        problems.Add($"Phím '{key}' đang là phím tạm dừng (holdToPauseKey), không thể gán thêm cho tay cầm");
                }
            }
        }

        if (toggleOk && KeyCodes.IsWheel(toggleCode))
            problems.Add("toggleKey không thể là con lăn chuột");
        if (mouseToggleOk && KeyCodes.IsWheel(mouseToggleCode))
            problems.Add("mouseToggleKey không thể là con lăn chuột");

        foreach (var proc in TargetProcesses ?? new List<string>())
        {
            if (proc.IndexOfAny(new[] { '\\', '/' }) >= 0)
                problems.Add($"targetProcesses chỉ ghi tên file, không ghi đường dẫn: '{proc}' (ví dụ \"RobloxPlayerBeta.exe\")");
        }

        return problems;
    }
}

public sealed class ConfigException(string message, Exception? inner = null) : Exception(message, inner);
