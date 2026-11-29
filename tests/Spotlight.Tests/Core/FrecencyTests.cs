using Spotlight.Core.Ranking;

namespace Spotlight.Tests.Core;

public class FrecencyTests
{
    private static readonly DateTimeOffset Now = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Never_used_has_no_boost()
    {
        Assert.Equal(0, Frecency.Boost(0, Now, Now));
    }

    [Fact]
    public void More_launches_boost_more()
    {
        Assert.True(Frecency.Boost(10, Now, Now) > Frecency.Boost(2, Now, Now));
    }

    [Fact]
    public void Boost_halves_after_one_half_life()
    {
        var fresh = Frecency.Boost(3, Now, Now);
        var aged = Frecency.Boost(3, Now.AddDays(-Frecency.HalfLifeDays), Now);

        Assert.Equal(fresh / 2, aged, precision: 6);
    }

    [Fact]
    public void Boost_never_exceeds_the_cap()
    {
        Assert.True(Frecency.Boost(int.MaxValue, Now, Now) <= Frecency.MaxBoost);
    }

    [Fact]
    public void Future_timestamps_do_not_inflate_the_boost()
    {
        Assert.Equal(Frecency.Boost(3, Now, Now), Frecency.Boost(3, Now.AddDays(5), Now), precision: 6);
    }
}
