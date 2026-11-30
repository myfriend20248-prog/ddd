namespace PadBridge.Core;

/// <summary>Small helpers for stick vectors.</summary>
public static class StickMath
{
    /// <summary>Converts a [-1,1] value to an XInput axis value: round(v * 32767), clamped.</summary>
    public static short ToAxis(float v)
    {
        if (float.IsNaN(v)) return 0;
        var scaled = Math.Round(Math.Clamp(v, -1f, 1f) * 32767.0, MidpointRounding.AwayFromZero);
        return (short)Math.Clamp(scaled, -32767, 32767);
    }

    /// <summary>Scales (x, y) down onto the unit circle if its length exceeds 1.</summary>
    public static (float X, float Y) ClampToCircle(float x, float y)
    {
        var len = MathF.Sqrt(x * x + y * y);
        if (len <= 1f || len == 0f) return (x, y);
        return (x / len, y / len);
    }
}
