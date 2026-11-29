namespace Spotlight.Core.Ranking;

/// <summary>Combines how often and how recently a result was used into a bounded ranking boost.</summary>
public static class Frecency
{
    public const double MaxBoost = 150;
    public const double HalfLifeDays = 14;

    public static double Boost(int useCount, DateTimeOffset lastUsed, DateTimeOffset now)
    {
        if (useCount <= 0)
        {
            return 0;
        }

        var ageDays = Math.Max(0, (now - lastUsed).TotalDays);
        var decay = Math.Pow(0.5, ageDays / HalfLifeDays);
        // 1.0 + (not 1 +): int arithmetic would overflow at int.MaxValue and yield NaN.
        return Math.Min(MaxBoost, 25 * Math.Log2(1.0 + useCount)) * decay;
    }
}
