using ServerAuthority;
using Xunit;

namespace ServerAuthority.Tests;

public class ClampingTests
{
    [Theory]
    [InlineData(0.5f, 0.5f, 60f, 0.5f)]    // at lower bound
    [InlineData(60f, 0.5f, 60f, 60f)]      // at upper bound
    [InlineData(0.0f, 0.5f, 60f, 0.5f)]    // below lower → clamped up
    [InlineData(120f, 0.5f, 60f, 60f)]     // above upper → clamped down
    [InlineData(5f, 0.5f, 60f, 5f)]        // inside range → unchanged
    public void ClampFloat_returns_clamped_value(float value, float min, float max, float expected)
    {
        Assert.Equal(expected, Clamping.ClampFloat(value, min, max));
    }

    [Theory]
    [InlineData(1, 1, 1000, 1)]
    [InlineData(1000, 1, 1000, 1000)]
    [InlineData(0, 1, 1000, 1)]
    [InlineData(50000, 1, 1000, 1000)]
    [InlineData(50, 1, 1000, 50)]
    public void ClampInt_returns_clamped_value(int value, int min, int max, int expected)
    {
        Assert.Equal(expected, Clamping.ClampInt(value, min, max));
    }
}
