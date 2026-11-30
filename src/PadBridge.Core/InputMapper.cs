namespace PadBridge.Core;

/// <summary>
/// Holds which bound inputs are currently down and computes the controller state.
/// Thread-safe: OnInput/OnWheel are called from the hook thread, Compute from the output thread (use a lock).
/// </summary>
public sealed class InputMapper
{
    /// <summary>How long a wheel notch keeps its target pressed.</summary>
    public const int WheelPulseMs = 80;

    private readonly object _lock = new();
    private readonly Dictionary<int, PadTarget> _bindings = new();
    private readonly HashSet<int> _down = new();
    private readonly Dictionary<int, long> _wheelUntil = new();
    private readonly float _walkScale;

    /// <summary>Builds the code -> target lookup from config. Invalid entries are skipped (Validate reports them).</summary>
    public InputMapper(AppConfig config)
    {
        ArgumentNullException.ThrowIfNull(config);
        _walkScale = (float)Math.Clamp(double.IsFinite(config.WalkScale) ? config.WalkScale : 0.5, 0.1, 1.0);

        int toggle = KeyCodes.TryParse(config.ToggleKey, out var t) ? t : -1;
        int mouseToggle = KeyCodes.TryParse(config.MouseToggleKey, out var mt) ? mt : -1;
        int pause = KeyCodes.TryParse(config.HoldToPauseKey, out var pk) ? pk : -1;

        foreach (var (key, targetName) in config.Bindings ?? new Dictionary<string, string>())
        {
            if (!KeyCodes.TryParse(key, out var code)) continue;
            if (code == toggle || code == mouseToggle || code == pause) continue; // toggle/pause keys are never bound
            if (!PadTargets.TryParse(targetName, out var target)) continue;
            _bindings[code] = target;
        }
    }

    /// <summary>Number of valid bindings (for the UI / diagnostics).</summary>
    public int BindingCount => _bindings.Count;

    /// <summary>True if this code is bound to a target.</summary>
    public bool IsMapped(int code) => _bindings.ContainsKey(code);

    /// <summary>Target bound to a code, or PadTarget.None.</summary>
    public PadTarget TargetOf(int code) => _bindings.TryGetValue(code, out var t) ? t : PadTarget.None;

    /// <summary>Records a key/mouse-button transition. Returns true if the code is bound (caller may block it). Key repeat (down while already down) is fine.</summary>
    public bool OnInput(int code, bool down)
    {
        if (!_bindings.ContainsKey(code)) return false;
        lock (_lock)
        {
            if (down) _down.Add(code);
            else _down.Remove(code);
        }
        return true;
    }

    /// <summary>Wheel notch (KeyCodes.WheelUp/WheelDown): target is held for WheelPulseMs from nowMs. Returns true if bound.</summary>
    public bool OnWheel(int code, long nowMs)
    {
        if (!_bindings.ContainsKey(code)) return false;
        lock (_lock)
        {
            _wheelUntil[code] = nowMs + WheelPulseMs;
        }
        return true;
    }

    /// <summary>Releases everything (used when emulation turns off or focus leaves the game).</summary>
    public void ReleaseAll()
    {
        lock (_lock)
        {
            _down.Clear();
            _wheelUntil.Clear();
        }
    }

    /// <summary>
    /// Computes the report. Buttons/D-pad from held targets; LT/RT = 255 when held; left stick from the four
    /// direction targets (opposites cancel, diagonal normalized to length 1, scaled by WalkScale while Walk held);
    /// right stick = mouse vector (already +Y up, in [-1,1]) plus right-stick direction keys, clamped to the unit circle.
    /// Axis conversion: short = round(v * 32767).
    /// </summary>
    public GamepadState Compute(long nowMs, float mouseX, float mouseY)
    {
        var held = CollectHeld(nowMs);

        var buttons = PadButtons.None;
        byte lt = 0, rt = 0;
        int lx = 0, ly = 0, rxKeys = 0, ryKeys = 0;
        bool walk = false;

        foreach (var target in held)
        {
            switch (target)
            {
                case PadTarget.LT: lt = 255; break;
                case PadTarget.RT: rt = 255; break;
                case PadTarget.LeftStickUp: ly += 1; break;
                case PadTarget.LeftStickDown: ly -= 1; break;
                case PadTarget.LeftStickLeft: lx -= 1; break;
                case PadTarget.LeftStickRight: lx += 1; break;
                case PadTarget.RightStickUp: ryKeys += 1; break;
                case PadTarget.RightStickDown: ryKeys -= 1; break;
                case PadTarget.RightStickLeft: rxKeys -= 1; break;
                case PadTarget.RightStickRight: rxKeys += 1; break;
                case PadTarget.LeftStickWalk: walk = true; break;
                default: buttons |= PadTargets.ToButton(target); break;
            }
        }

        // Left stick: digital directions -> unit vector.
        float lfx = lx, lfy = ly;
        var len = MathF.Sqrt(lfx * lfx + lfy * lfy);
        if (len > 0)
        {
            lfx /= len;
            lfy /= len;
            if (walk)
            {
                lfx *= _walkScale;
                lfy *= _walkScale;
            }
        }

        // Right stick: mouse vector + key directions (keys count as full deflection), clamped to the circle.
        float mx = float.IsFinite(mouseX) ? mouseX : 0f;
        float my = float.IsFinite(mouseY) ? mouseY : 0f;
        var (rfx, rfy) = StickMath.ClampToCircle(mx + rxKeys, my + ryKeys);

        return new GamepadState(
            buttons,
            lt,
            rt,
            StickMath.ToAxis(lfx),
            StickMath.ToAxis(lfy),
            StickMath.ToAxis(rfx),
            StickMath.ToAxis(rfy));
    }

    /// <summary>Snapshot of currently held targets (for the UI).</summary>
    public IReadOnlyCollection<PadTarget> HeldTargets(long nowMs) => CollectHeld(nowMs);

    private HashSet<PadTarget> CollectHeld(long nowMs)
    {
        var held = new HashSet<PadTarget>();
        lock (_lock)
        {
            foreach (var code in _down)
            {
                if (_bindings.TryGetValue(code, out var t)) held.Add(t);
            }

            if (_wheelUntil.Count > 0)
            {
                List<int>? expired = null;
                foreach (var (code, until) in _wheelUntil)
                {
                    if (nowMs < until)
                    {
                        if (_bindings.TryGetValue(code, out var t)) held.Add(t);
                    }
                    else
                    {
                        (expired ??= new List<int>()).Add(code);
                    }
                }
                if (expired is not null)
                    foreach (var code in expired) _wheelUntil.Remove(code);
            }
        }
        return held;
    }
}
