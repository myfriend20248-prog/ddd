namespace PadBridge.Core;

/// <summary>
/// Turns relative mouse movement into a right-stick vector. Not thread-safe: call from the output loop only.
/// Algorithm: every Update is recorded as a sample (dx, dy, duration = time since the previous Update). The oldest
/// samples are dropped while the rest still cover at least SmoothingMs, so the kept samples span
/// max(SmoothingMs, latest tick). velocity = sum / covered seconds;
/// magnitude m = clamp(speed * Sensitivity / FullSpeedCountsPerSecond, 0, 1); if m &lt; 0.002 -> (0,0);
/// m = m^Curve; out = AntiDeadzone + (1 - AntiDeadzone) * m; vector = direction * out.
/// Screen +dy (down) maps to stick -Y (down) unless InvertY. Output is inside the unit circle.
/// </summary>
public sealed class MouseStickMapper
{
    /// <summary>Magnitudes below this are treated as "not moving" (avoids anti-deadzone drift).</summary>
    public const double StopThreshold = 0.002;

    /// <summary>Duration assumed for the first Update after construction/Reset (one tick at 250 Hz).</summary>
    public const long NominalTickMs = 4;

    private readonly Queue<Sample> _samples = new();
    private long _sumX;
    private long _sumY;
    private long _covered;
    private long? _lastUpdateMs;

    private readonly record struct Sample(long DurationMs, int Dx, int Dy);

    public MouseStickMapper(MouseSettings settings)
    {
        Settings = settings ?? throw new ArgumentNullException(nameof(settings));
    }

    /// <summary>Replace settings (e.g. after config reload) without losing state.</summary>
    public MouseSettings Settings { get; set; }

    /// <summary>dx/dy = mouse movement accumulated since the previous call, in screen pixels (+y = down).</summary>
    public (float X, float Y) Update(long nowMs, int dx, int dy)
    {
        var s = Settings;

        long duration = _lastUpdateMs is long last ? nowMs - last : NominalTickMs;
        if (duration < 1) duration = 1; // same-ms calls or clock going backwards
        _lastUpdateMs = nowMs;

        _samples.Enqueue(new Sample(duration, dx, dy));
        _sumX += dx;
        _sumY += dy;
        _covered += duration;

        // Keep the smallest suffix of samples that still covers SmoothingMs (always at least the newest one).
        long smoothing = Math.Max(0, s.SmoothingMs);
        while (_samples.Count > 1 && _covered - _samples.Peek().DurationMs >= smoothing)
        {
            var old = _samples.Dequeue();
            _sumX -= old.Dx;
            _sumY -= old.Dy;
            _covered -= old.DurationMs;
        }

        if (_sumX == 0 && _sumY == 0)
            return (0f, 0f);

        double seconds = _covered / 1000.0;
        double vx = _sumX / seconds;
        double vy = _sumY / seconds;
        double speed = Math.Sqrt(vx * vx + vy * vy);
        if (!(speed > 0)) return (0f, 0f);

        double fullSpeed = s.FullSpeedCountsPerSecond > 0 ? s.FullSpeedCountsPerSecond : 2500;
        double m = Math.Clamp(speed * s.Sensitivity / fullSpeed, 0, 1);
        if (m < StopThreshold) return (0f, 0f);

        double curve = s.Curve > 0 ? s.Curve : 1.0;
        m = Math.Pow(m, curve);
        double anti = Math.Clamp(s.AntiDeadzone, 0, 0.9);
        double outMag = Math.Min(1.0, anti + (1.0 - anti) * m);

        double dirX = vx / speed;
        double dirY = -vy / speed; // screen down (+dy) -> stick down (-Y)
        if (s.InvertX) dirX = -dirX;
        if (s.InvertY) dirY = -dirY;

        return StickMath.ClampToCircle((float)(dirX * outMag), (float)(dirY * outMag));
    }

    /// <summary>Forget history (call when capture starts/stops).</summary>
    public void Reset()
    {
        _samples.Clear();
        _sumX = 0;
        _sumY = 0;
        _covered = 0;
        _lastUpdateMs = null;
    }
}
