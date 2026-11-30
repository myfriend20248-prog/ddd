namespace PadBridge.Core;

public static class PadTargets
{
    private static readonly Dictionary<string, PadTarget> Aliases = new(StringComparer.OrdinalIgnoreCase)
    {
        ["L1"] = PadTarget.LB,
        ["R1"] = PadTarget.RB,
        ["L2"] = PadTarget.LT,
        ["R2"] = PadTarget.RT,
        ["L3"] = PadTarget.LS,
        ["R3"] = PadTarget.RS,
        ["LeftShoulder"] = PadTarget.LB,
        ["RightShoulder"] = PadTarget.RB,
        ["LeftTrigger"] = PadTarget.LT,
        ["RightTrigger"] = PadTarget.RT,
        ["LeftThumb"] = PadTarget.LS,
        ["RightThumb"] = PadTarget.RS,
        ["Select"] = PadTarget.Back,
        ["View"] = PadTarget.Back,
        ["Menu"] = PadTarget.Start,
        ["Home"] = PadTarget.Guide,
        ["Xbox"] = PadTarget.Guide,
        ["Up"] = PadTarget.DPadUp,
        ["Down"] = PadTarget.DPadDown,
        ["Left"] = PadTarget.DPadLeft,
        ["Right"] = PadTarget.DPadRight,
        ["Walk"] = PadTarget.LeftStickWalk,
    };

    /// <summary>
    /// Parses a target name, case-insensitive. Accepts the PadTarget enum names plus aliases:
    /// "L1"=LB, "R1"=RB, "L2"=LT, "R2"=RT, "L3"=LS, "R3"=RS, "Select"/"View"=Back, "Menu"=Start, "Home"/"Xbox"=Guide,
    /// "Up"/"Down"/"Left"/"Right"=DPad*, "Walk"=LeftStickWalk. "None" and unknown names return false.
    /// </summary>
    public static bool TryParse(string? name, out PadTarget target)
    {
        target = PadTarget.None;
        if (string.IsNullOrWhiteSpace(name)) return false;
        var trimmed = name.Trim();

        if (Aliases.TryGetValue(trimmed, out target)) return true;

        // Only accept real enum member names (Enum.TryParse would also accept numbers like "3").
        foreach (var value in Enum.GetValues<PadTarget>())
        {
            if (value != PadTarget.None && string.Equals(value.ToString(), trimmed, StringComparison.OrdinalIgnoreCase))
            {
                target = value;
                return true;
            }
        }

        target = PadTarget.None;
        return false;
    }

    /// <summary>Human-readable label used by the UI, e.g. "A", "LB", "Left stick up".</summary>
    public static string Describe(PadTarget target) => target switch
    {
        PadTarget.None => "(không)",
        PadTarget.A => "A",
        PadTarget.B => "B",
        PadTarget.X => "X",
        PadTarget.Y => "Y",
        PadTarget.LB => "LB",
        PadTarget.RB => "RB",
        PadTarget.LT => "LT",
        PadTarget.RT => "RT",
        PadTarget.Back => "Back",
        PadTarget.Start => "Start",
        PadTarget.Guide => "Guide (Xbox)",
        PadTarget.LS => "LS (bấm cần trái)",
        PadTarget.RS => "RS (bấm cần phải)",
        PadTarget.DPadUp => "D-pad lên",
        PadTarget.DPadDown => "D-pad xuống",
        PadTarget.DPadLeft => "D-pad trái",
        PadTarget.DPadRight => "D-pad phải",
        PadTarget.LeftStickUp => "Cần trái lên",
        PadTarget.LeftStickDown => "Cần trái xuống",
        PadTarget.LeftStickLeft => "Cần trái sang trái",
        PadTarget.LeftStickRight => "Cần trái sang phải",
        PadTarget.RightStickUp => "Cần phải lên",
        PadTarget.RightStickDown => "Cần phải xuống",
        PadTarget.RightStickLeft => "Cần phải sang trái",
        PadTarget.RightStickRight => "Cần phải sang phải",
        PadTarget.LeftStickWalk => "Đi chậm (Walk)",
        _ => target.ToString(),
    };

    /// <summary>Controller button bit for a button-like target, or PadButtons.None for sticks/triggers/walk.</summary>
    public static PadButtons ToButton(PadTarget target) => target switch
    {
        PadTarget.A => PadButtons.A,
        PadTarget.B => PadButtons.B,
        PadTarget.X => PadButtons.X,
        PadTarget.Y => PadButtons.Y,
        PadTarget.LB => PadButtons.LeftShoulder,
        PadTarget.RB => PadButtons.RightShoulder,
        PadTarget.Back => PadButtons.Back,
        PadTarget.Start => PadButtons.Start,
        PadTarget.Guide => PadButtons.Guide,
        PadTarget.LS => PadButtons.LeftThumb,
        PadTarget.RS => PadButtons.RightThumb,
        PadTarget.DPadUp => PadButtons.DPadUp,
        PadTarget.DPadDown => PadButtons.DPadDown,
        PadTarget.DPadLeft => PadButtons.DPadLeft,
        PadTarget.DPadRight => PadButtons.DPadRight,
        _ => PadButtons.None,
    };
}
