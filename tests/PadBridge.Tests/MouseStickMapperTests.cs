using PadBridge.Core;
using Xunit;

namespace PadBridge.Tests;

public class MouseStickMapperTests
{
    private static MouseSettings Settings(double antiDeadzone = 0.2, int smoothingMs = 30, double sens = 1.0, double curve = 1.0) => new()
    {
        Sensitivity = sens,
        FullSpeedCountsPerSecond = 2500,
        AntiDeadzone = antiDeadzone,
        Curve = curve,
        SmoothingMs = smoothingMs,
    };

    private static double Len((float X, float Y) v) => Math.Sqrt(v.X * v.X + v.Y * v.Y);

    /// <summary>Feeds a constant speed (pixels/second) for the given duration at 4 ms ticks; returns the last output.</summary>
    private static (float X, float Y) Feed(MouseStickMapper m, ref long t, double vx, double vy, int durationMs, int tickMs = 4)
    {
        (float, float) last = (0, 0);
        double carryX = 0, carryY = 0;
        for (int elapsed = 0; elapsed < durationMs; elapsed += tickMs)
        {
            t += tickMs;
            carryX += vx * tickMs / 1000.0;
            carryY += vy * tickMs / 1000.0;
            int dx = (int)Math.Truncate(carryX);
            int dy = (int)Math.Truncate(carryY);
            carryX -= dx;
            carryY -= dy;
            last = m.Update(t, dx, dy);
        }
        return last;
    }

    [Fact]
    public void NoMovement_IsZero()
    {
        var m = new MouseStickMapper(Settings());
        long t = 0;
        for (int i = 0; i < 20; i++)
            Assert.Equal((0f, 0f), m.Update(t += 4, 0, 0));
    }

    [Fact]
    public void PositiveDx_GivesPositiveX()
    {
        var m = new MouseStickMapper(Settings());
        long t = 0;
        var v = Feed(m, ref t, 1000, 0, 100);
        Assert.True(v.X > 0);
        Assert.Equal(0f, v.Y, 3);
    }

    [Fact]
    public void PositiveDy_GivesNegativeY_AndInvertYFlips()
    {
        var m = new MouseStickMapper(Settings());
        long t = 0;
        var v = Feed(m, ref t, 0, 1000, 100);
        Assert.True(v.Y < 0);
        Assert.Equal(0f, v.X, 3);

        var inv = Settings();
        inv.InvertY = true;
        var mi = new MouseStickMapper(inv);
        t = 0;
        var vi = Feed(mi, ref t, 0, 1000, 100);
        Assert.True(vi.Y > 0);
    }

    [Fact]
    public void InvertX_Flips()
    {
        var s = Settings();
        s.InvertX = true;
        var m = new MouseStickMapper(s);
        long t = 0;
        Assert.True(Feed(m, ref t, 1000, 0, 100).X < 0);
    }

    [Fact]
    public void SteadySpeed_MatchesFormula()
    {
        // 1250 px/s with full speed 2500 -> m = 0.5 -> out = 0.2 + 0.8 * 0.5 = 0.6
        var m = new MouseStickMapper(Settings());
        long t = 0;
        var v = Feed(m, ref t, 1250, 0, 200);
        Assert.InRange(v.X, 0.58f, 0.62f);
    }

    [Fact]
    public void Sensitivity_ScalesSpeed()
    {
        // 625 px/s * sens 2 / 2500 = 0.5 -> 0.6
        var m = new MouseStickMapper(Settings(sens: 2.0));
        long t = 0;
        var v = Feed(m, ref t, 625, 0, 200);
        Assert.InRange(v.X, 0.58f, 0.62f);
    }

    [Fact]
    public void Curve_ReducesSlowSpeeds()
    {
        var lin = new MouseStickMapper(Settings(antiDeadzone: 0));
        var sq = new MouseStickMapper(Settings(antiDeadzone: 0, curve: 2));
        long t1 = 0, t2 = 0;
        var a = Feed(lin, ref t1, 1250, 0, 200);
        var b = Feed(sq, ref t2, 1250, 0, 200);
        Assert.InRange(a.X, 0.48f, 0.52f);
        Assert.InRange(b.X, 0.23f, 0.27f);
    }

    [Fact]
    public void FastMovement_SaturatesAtOne()
    {
        var m = new MouseStickMapper(Settings());
        long t = 0;
        var v = Feed(m, ref t, 50000, 50000, 100);
        Assert.InRange(Len(v), 0.999, 1.0001);
        Assert.True(v.X > 0 && v.Y < 0);
    }

    [Fact]
    public void TinyMovement_StartsAtAntiDeadzone()
    {
        var m = new MouseStickMapper(Settings(antiDeadzone: 0.25));
        long t = 0;
        // Fill the window first, then 1 pixel in a ~32 ms window = ~31 px/s -> m ~= 0.0125 -> out ~= 0.26
        for (int i = 0; i < 10; i++) m.Update(t += 4, 0, 0);
        var v = m.Update(t += 4, 1, 0);
        Assert.InRange(v.X, 0.25f, 0.28f);
    }

    [Fact]
    public void ReturnsToZero_AfterSmoothingWindow()
    {
        var m = new MouseStickMapper(Settings(smoothingMs: 30));
        long t = 0;
        Assert.True(Len(Feed(m, ref t, 2000, 0, 100)) > 0.5);
        // Stop moving: within one window (+ one tick) the output must be exactly zero.
        (float X, float Y) v = (1, 1);
        for (int i = 0; i < 9; i++) v = m.Update(t += 4, 0, 0);
        Assert.Equal((0f, 0f), v);
    }

    [Fact]
    public void ZeroSmoothing_UsesOnlyCurrentTick()
    {
        var m = new MouseStickMapper(Settings(smoothingMs: 0));
        long t = 0;
        m.Update(t += 4, 0, 0);
        var moving = m.Update(t += 4, 5, 0); // 5 px in 4 ms = 1250 px/s -> 0.6
        Assert.InRange(moving.X, 0.58f, 0.62f);
        Assert.Equal((0f, 0f), m.Update(t += 4, 0, 0));
    }

    [Fact]
    public void Reset_ForgetsHistory()
    {
        var m = new MouseStickMapper(Settings());
        long t = 0;
        Feed(m, ref t, 2000, 0, 100);
        m.Reset();
        Assert.Equal((0f, 0f), m.Update(t += 4, 0, 0));
    }

    [Fact]
    public void Output_NeverOutsideUnitCircle()
    {
        var rnd = new Random(1234);
        foreach (var anti in new[] { 0.0, 0.2, 0.9 })
        foreach (var curve in new[] { 0.2, 1.0, 5.0 })
        foreach (var smoothing in new[] { 0, 8, 30, 200 })
        {
            var m = new MouseStickMapper(Settings(anti, smoothing, sens: 20, curve: curve));
            long t = 0;
            for (int i = 0; i < 500; i++)
            {
                t += rnd.Next(1, 10);
                var v = m.Update(t, rnd.Next(-500, 501), rnd.Next(-500, 501));
                Assert.True(Len(v) <= 1.0001, $"len {Len(v)} anti {anti} curve {curve} smoothing {smoothing}");
                Assert.True(float.IsFinite(v.X) && float.IsFinite(v.Y));
            }
        }
    }

    [Fact]
    public void SettingsCanBeSwappedLive()
    {
        var m = new MouseStickMapper(Settings());
        long t = 0;
        var before = Feed(m, ref t, 625, 0, 100);
        m.Settings = Settings(sens: 2.0);
        var after = Feed(m, ref t, 625, 0, 100);
        Assert.True(after.X > before.X);
    }
}
