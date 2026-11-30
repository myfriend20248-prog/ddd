using PadBridge.Core;
using Xunit;

namespace PadBridge.Tests;

public class KeyCodesTests
{
    [Theory]
    [InlineData("W", 0x57)]
    [InlineData("w", 0x57)]
    [InlineData("Space", 0x20)]
    [InlineData("SPACE", 0x20)]
    [InlineData("1", 0x31)]
    [InlineData("D1", 0x31)]
    [InlineData("F8", 0x77)]
    [InlineData("F24", 0x87)]
    [InlineData("LShift", 0xA0)]
    [InlineData("LeftShift", 0xA0)]
    [InlineData("RShift", 0xA1)]
    [InlineData("LCtrl", 0xA2)]
    [InlineData("LControl", 0xA2)]
    [InlineData("LeftCtrl", 0xA2)]
    [InlineData("RAlt", 0xA5)]
    [InlineData("Esc", 0x1B)]
    [InlineData("Escape", 0x1B)]
    [InlineData("Enter", 0x0D)]
    [InlineData("Up", 0x26)]
    [InlineData("Numpad5", 0x65)]
    [InlineData("Semicolon", 0xBA)]
    [InlineData("Grave", 0xC0)]
    [InlineData("MouseLeft", KeyCodes.MouseLeft)]
    [InlineData("mouseright", KeyCodes.MouseRight)]
    [InlineData("MouseX2", KeyCodes.MouseX2)]
    [InlineData("WheelUp", KeyCodes.WheelUp)]
    [InlineData("WheelDown", KeyCodes.WheelDown)]
    [InlineData(" Space ", 0x20)]
    public void TryParse_KnownNames(string name, int expected)
    {
        Assert.True(KeyCodes.TryParse(name, out var code));
        Assert.Equal(expected, code);
    }

    [Theory]
    [InlineData("")]
    [InlineData(null)]
    [InlineData("Foo")]
    [InlineData("F25")]
    [InlineData("Mouse9")]
    public void TryParse_UnknownNames(string? name)
    {
        Assert.False(KeyCodes.TryParse(name, out _));
    }

    [Fact]
    public void GetName_RoundTripsForAllCanonicalNames()
    {
        foreach (var name in KeyCodes.CanonicalNames)
        {
            Assert.True(KeyCodes.TryParse(name, out var code), name);
            Assert.Equal(name, KeyCodes.GetName(code));
        }
    }

    [Fact]
    public void GetName_UnnamedCodeUsesHexAndParsesBack()
    {
        var name = KeyCodes.GetName(0xE9);
        Assert.Equal("VK_0xE9", name);
        Assert.True(KeyCodes.TryParse(name, out var code));
        Assert.Equal(0xE9, code);
    }

    [Fact]
    public void Aliases_MapToCanonicalNames()
    {
        Assert.True(KeyCodes.TryParse("LeftShift", out var c1));
        Assert.Equal("LShift", KeyCodes.GetName(c1));
        Assert.True(KeyCodes.TryParse("D0", out var c2));
        Assert.Equal("0", KeyCodes.GetName(c2));
        Assert.True(KeyCodes.TryParse("esc", out var c3));
        Assert.Equal("Escape", KeyCodes.GetName(c3));
    }

    [Fact]
    public void MouseAndWheelClassification()
    {
        Assert.True(KeyCodes.IsMouseButton(KeyCodes.MouseLeft));
        Assert.True(KeyCodes.IsMouseButton(KeyCodes.MouseX2));
        Assert.False(KeyCodes.IsMouseButton(0x57));
        Assert.True(KeyCodes.IsWheel(KeyCodes.WheelUp));
        Assert.False(KeyCodes.IsWheel(KeyCodes.MouseMiddle));
    }
}
