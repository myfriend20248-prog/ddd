using PadBridge.Core;
using Xunit;

namespace PadBridge.Tests;

public class PadTargetsTests
{
    [Theory]
    [InlineData("A", PadTarget.A)]
    [InlineData("a", PadTarget.A)]
    [InlineData("LB", PadTarget.LB)]
    [InlineData("L1", PadTarget.LB)]
    [InlineData("R1", PadTarget.RB)]
    [InlineData("L2", PadTarget.LT)]
    [InlineData("r2", PadTarget.RT)]
    [InlineData("L3", PadTarget.LS)]
    [InlineData("R3", PadTarget.RS)]
    [InlineData("Select", PadTarget.Back)]
    [InlineData("View", PadTarget.Back)]
    [InlineData("Menu", PadTarget.Start)]
    [InlineData("Home", PadTarget.Guide)]
    [InlineData("Xbox", PadTarget.Guide)]
    [InlineData("Up", PadTarget.DPadUp)]
    [InlineData("Down", PadTarget.DPadDown)]
    [InlineData("Left", PadTarget.DPadLeft)]
    [InlineData("Right", PadTarget.DPadRight)]
    [InlineData("Walk", PadTarget.LeftStickWalk)]
    [InlineData("leftstickup", PadTarget.LeftStickUp)]
    [InlineData("RightStickLeft", PadTarget.RightStickLeft)]
    public void TryParse_NamesAndAliases(string name, PadTarget expected)
    {
        Assert.True(PadTargets.TryParse(name, out var t));
        Assert.Equal(expected, t);
    }

    [Theory]
    [InlineData("None")]
    [InlineData("")]
    [InlineData(null)]
    [InlineData("3")]
    [InlineData("Jump")]
    public void TryParse_RejectsNoneNumbersAndUnknown(string? name)
    {
        Assert.False(PadTargets.TryParse(name, out _));
    }

    [Fact]
    public void Describe_KeepsButtonNamesAndCoversAllTargets()
    {
        Assert.Equal("A", PadTargets.Describe(PadTarget.A));
        Assert.Equal("LB", PadTargets.Describe(PadTarget.LB));
        Assert.Equal("RT", PadTargets.Describe(PadTarget.RT));
        foreach (var t in Enum.GetValues<PadTarget>())
            Assert.False(string.IsNullOrWhiteSpace(PadTargets.Describe(t)));
    }

    [Fact]
    public void EveryEnumNameParses()
    {
        foreach (var t in Enum.GetValues<PadTarget>().Where(t => t != PadTarget.None))
        {
            Assert.True(PadTargets.TryParse(t.ToString(), out var parsed));
            Assert.Equal(t, parsed);
        }
    }
}
