using PadBridge.Core;
using Xunit;

namespace PadBridge.Tests;

public class InputMapperTests
{
    private static int K(string name) => KeyCodes.TryParse(name, out var c) ? c : throw new ArgumentException(name);

    private static InputMapper DefaultMapper() => new(AppConfig.CreateDefault());

    [Fact]
    public void NothingHeld_IsNeutral()
    {
        var m = DefaultMapper();
        Assert.Equal(GamepadState.Neutral, m.Compute(0, 0, 0));
    }

    [Fact]
    public void IsMapped_AndOnInputReturnValue()
    {
        var m = DefaultMapper();
        Assert.True(m.IsMapped(K("W")));
        Assert.False(m.IsMapped(K("Z")));
        Assert.False(m.IsMapped(K("F8"))); // toggle key
        Assert.True(m.OnInput(K("Space"), true));
        Assert.False(m.OnInput(K("Z"), true));
    }

    [Fact]
    public void ButtonsTriggersAndDpad()
    {
        var m = DefaultMapper();
        m.OnInput(K("Space"), true);       // A
        m.OnInput(K("E"), true);           // X
        m.OnInput(K("Q"), true);           // LB
        m.OnInput(K("Up"), true);          // DPadUp
        m.OnInput(K("Tab"), true);         // Back
        m.OnInput(KeyCodes.MouseLeft, true);  // RT
        m.OnInput(KeyCodes.MouseRight, true); // LT
        m.OnInput(K("LShift"), true);      // LS
        var s = m.Compute(0, 0, 0);
        Assert.Equal(PadButtons.A | PadButtons.X | PadButtons.LeftShoulder | PadButtons.DPadUp | PadButtons.Back | PadButtons.LeftThumb, s.Buttons);
        Assert.Equal(255, s.RightTrigger);
        Assert.Equal(255, s.LeftTrigger);

        m.OnInput(K("Space"), false);
        m.OnInput(KeyCodes.MouseLeft, false);
        s = m.Compute(0, 0, 0);
        Assert.False(s.Buttons.HasFlag(PadButtons.A));
        Assert.Equal(0, s.RightTrigger);
        Assert.Equal(255, s.LeftTrigger);
    }

    [Fact]
    public void LeftStick_CardinalAndDiagonal()
    {
        var m = DefaultMapper();
        m.OnInput(K("W"), true);
        var s = m.Compute(0, 0, 0);
        Assert.Equal(0, s.LeftX);
        Assert.Equal(32767, s.LeftY);

        m.OnInput(K("D"), true);
        s = m.Compute(0, 0, 0);
        Assert.InRange(s.LeftX, 23169, 23171);
        Assert.InRange(s.LeftY, 23169, 23171);

        m.OnInput(K("W"), false);
        m.OnInput(K("D"), false);
        m.OnInput(K("S"), true);
        m.OnInput(K("A"), true);
        s = m.Compute(0, 0, 0);
        Assert.InRange(s.LeftX, -23171, -23169);
        Assert.InRange(s.LeftY, -23171, -23169);
    }

    [Fact]
    public void LeftStick_OppositesCancel()
    {
        var m = DefaultMapper();
        m.OnInput(K("A"), true);
        m.OnInput(K("D"), true);
        var s = m.Compute(0, 0, 0);
        Assert.Equal(0, s.LeftX);
        Assert.Equal(0, s.LeftY);

        m.OnInput(K("W"), true);
        s = m.Compute(0, 0, 0);
        Assert.Equal(0, s.LeftX);
        Assert.Equal(32767, s.LeftY);
    }

    [Fact]
    public void WalkModifier_ScalesLeftStick()
    {
        var cfg = AppConfig.CreateDefault();
        cfg.WalkScale = 0.5;
        var m = new InputMapper(cfg);
        m.OnInput(K("W"), true);
        m.OnInput(K("LCtrl"), true);
        var s = m.Compute(0, 0, 0);
        Assert.InRange(s.LeftY, 16383, 16384);
        Assert.Equal(0, s.LeftX);

        // Walk alone does not move the stick.
        m.OnInput(K("W"), false);
        s = m.Compute(0, 0, 0);
        Assert.Equal(0, s.LeftY);
    }

    [Fact]
    public void WheelPulse_ExpiresAfterPulseTime()
    {
        var m = DefaultMapper();
        Assert.True(m.OnWheel(KeyCodes.WheelUp, 1000)); // RB
        Assert.True(m.Compute(1000, 0, 0).Buttons.HasFlag(PadButtons.RightShoulder));
        Assert.True(m.Compute(1000 + InputMapper.WheelPulseMs - 1, 0, 0).Buttons.HasFlag(PadButtons.RightShoulder));
        Assert.False(m.Compute(1000 + InputMapper.WheelPulseMs, 0, 0).Buttons.HasFlag(PadButtons.RightShoulder));
        Assert.False(m.Compute(5000, 0, 0).Buttons.HasFlag(PadButtons.RightShoulder));
    }

    [Fact]
    public void WheelPulse_UnboundReturnsFalse()
    {
        var cfg = AppConfig.CreateDefault();
        cfg.Bindings.Remove("WheelDown");
        var m = new InputMapper(cfg);
        Assert.False(m.OnWheel(KeyCodes.WheelDown, 0));
    }

    [Fact]
    public void ReleaseAll_ClearsEverything()
    {
        var m = DefaultMapper();
        m.OnInput(K("W"), true);
        m.OnInput(K("Space"), true);
        m.OnWheel(KeyCodes.WheelUp, 0);
        m.ReleaseAll();
        Assert.Equal(GamepadState.Neutral, m.Compute(1, 0, 0));
        Assert.Empty(m.HeldTargets(1));
    }

    [Fact]
    public void RightStick_MousePlusKeys_ClampedToUnitCircle()
    {
        var cfg = AppConfig.CreateDefault();
        cfg.Bindings["I"] = "RightStickUp";
        cfg.Bindings["L"] = "RightStickRight";
        var m = new InputMapper(cfg);

        // Mouse only.
        var s = m.Compute(0, 0.5f, -0.25f);
        Assert.InRange(s.RightX, 16383, 16384);
        Assert.InRange(s.RightY, -8192, -8191);

        // Key + mouse in the same direction saturates at 1.
        m.OnInput(K("L"), true);
        s = m.Compute(0, 0.8f, 0f);
        Assert.Equal(32767, s.RightX);
        Assert.Equal(0, s.RightY);

        // Two keys: diagonal clamped to the circle.
        m.OnInput(K("I"), true);
        s = m.Compute(0, 0f, 0f);
        Assert.InRange(s.RightX, 23169, 23171);
        Assert.InRange(s.RightY, 23169, 23171);
        var len = Math.Sqrt((double)s.RightX * s.RightX + (double)s.RightY * s.RightY);
        Assert.True(len <= 32767.5);
    }

    [Fact]
    public void TwoKeysOnOneTarget_HeldWhileEitherHeld()
    {
        var m = DefaultMapper(); // V and MouseMiddle are both RS
        m.OnInput(K("V"), true);
        m.OnInput(KeyCodes.MouseMiddle, true);
        m.OnInput(K("V"), false);
        Assert.True(m.Compute(0, 0, 0).Buttons.HasFlag(PadButtons.RightThumb));
        m.OnInput(KeyCodes.MouseMiddle, false);
        Assert.False(m.Compute(0, 0, 0).Buttons.HasFlag(PadButtons.RightThumb));
    }

    [Fact]
    public void KeyRepeat_IsHarmless()
    {
        var m = DefaultMapper();
        m.OnInput(K("Space"), true);
        m.OnInput(K("Space"), true);
        m.OnInput(K("Space"), true);
        m.OnInput(K("Space"), false);
        Assert.False(m.Compute(0, 0, 0).Buttons.HasFlag(PadButtons.A));
    }

    [Fact]
    public void InvalidBindings_AreSkipped()
    {
        var cfg = new AppConfig();
        cfg.Bindings["Foo"] = "A";
        cfg.Bindings["G"] = "Jump";
        cfg.Bindings["H"] = "B";
        cfg.Bindings["F8"] = "Y"; // toggle key is never bound
        var m = new InputMapper(cfg);
        Assert.Equal(1, m.BindingCount);
        Assert.True(m.IsMapped(K("H")));
        Assert.False(m.IsMapped(K("F8")));
    }

    [Fact]
    public void HeldTargets_ReportsCurrentTargets()
    {
        var m = DefaultMapper();
        m.OnInput(K("W"), true);
        m.OnInput(K("Space"), true);
        var held = m.HeldTargets(0);
        Assert.Contains(PadTarget.LeftStickUp, held);
        Assert.Contains(PadTarget.A, held);
        Assert.Equal(2, held.Count);
    }

    [Fact]
    public void ConcurrentUse_DoesNotThrow()
    {
        var m = DefaultMapper();
        var codes = new[] { K("W"), K("A"), K("S"), K("D"), K("Space"), KeyCodes.MouseLeft };
        using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(300));
        var writer = Task.Run(() =>
        {
            var i = 0;
            while (!cts.IsCancellationRequested)
            {
                m.OnInput(codes[i % codes.Length], i % 2 == 0);
                m.OnWheel(KeyCodes.WheelUp, i);
                i++;
            }
        });
        var reader = Task.Run(() =>
        {
            long t = 0;
            while (!cts.IsCancellationRequested) { m.Compute(t++, 0.1f, 0.1f); m.HeldTargets(t); }
        });
        Task.WaitAll(writer, reader);
    }
}
