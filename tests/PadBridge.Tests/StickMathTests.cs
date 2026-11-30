using PadBridge.Core;
using Xunit;

namespace PadBridge.Tests;

public class StickMathTests
{
    [Theory]
    [InlineData(0f, 0)]
    [InlineData(1f, 32767)]
    [InlineData(-1f, -32767)]
    [InlineData(2f, 32767)]
    [InlineData(-5f, -32767)]
    [InlineData(0.5f, 16384)]
    [InlineData(float.NaN, 0)]
    public void ToAxis(float v, short expected) => Assert.Equal(expected, StickMath.ToAxis(v));

    [Fact]
    public void ClampToCircle_LeavesShortVectorsAndScalesLongOnes()
    {
        Assert.Equal((0.3f, 0.4f), StickMath.ClampToCircle(0.3f, 0.4f));
        var (x, y) = StickMath.ClampToCircle(3f, 4f);
        Assert.Equal(0.6f, x, 4);
        Assert.Equal(0.8f, y, 4);
        Assert.Equal((0f, 0f), StickMath.ClampToCircle(0f, 0f));
    }
}
