namespace PadBridge.Core;

/// <summary>Something on the virtual controller that a key or mouse button can drive.</summary>
public enum PadTarget
{
    None = 0,
    // Face buttons
    A, B, X, Y,
    // Shoulders / triggers (LT/RT are analog, pressed = 255)
    LB, RB, LT, RT,
    // Menu buttons
    Back, Start, Guide,
    // Stick clicks (L3 / R3)
    LS, RS,
    // D-pad
    DPadUp, DPadDown, DPadLeft, DPadRight,
    // Left stick directions (digital keys -> full deflection, diagonals normalized to the unit circle)
    LeftStickUp, LeftStickDown, LeftStickLeft, LeftStickRight,
    // Right stick directions (added to the mouse vector, clamped to the unit circle)
    RightStickUp, RightStickDown, RightStickLeft, RightStickRight,
    // Modifier: while held, the left stick is scaled by AppConfig.WalkScale
    LeftStickWalk,
}
