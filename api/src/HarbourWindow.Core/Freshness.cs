namespace HarbourWindow.Core;

public enum FreshnessStatus
{
    /// <summary>Never observed.</summary>
    Unknown,

    /// <summary>The newest accepted reading is no older than <c>stale_after</c>.</summary>
    Live,

    /// <summary>Older than <c>stale_after</c>, no older than <c>offline_after</c>.</summary>
    Stale,

    /// <summary>Older than <c>offline_after</c> (3 days): the buoy may be out of the water.</summary>
    Offline,
}

/// <summary>How old a station's newest reading is. <see cref="Age"/> is null when it was never observed.</summary>
public readonly record struct FreshnessResult(FreshnessStatus Status, TimeSpan? Age);

public static class Freshness
{
    /// <summary>
    /// Each boundary belongs to the fresher state: exactly <paramref name="staleAfter"/> is still live,
    /// and exactly <paramref name="offlineAfter"/> is still stale. "Older than" means strictly older.
    /// A reading stamped slightly ahead of <paramref name="now"/> (allowed up to 10 minutes) counts as age 0.
    /// </summary>
    public static FreshnessResult Evaluate(
        DateTimeOffset? lastObservationAt, TimeSpan staleAfter, TimeSpan offlineAfter, DateTimeOffset now)
    {
        if (staleAfter <= TimeSpan.Zero || offlineAfter < staleAfter)
        {
            throw new ArgumentException($"Need 0 < staleAfter ({staleAfter}) <= offlineAfter ({offlineAfter}).", nameof(staleAfter));
        }

        if (lastObservationAt is not { } last)
        {
            return new FreshnessResult(FreshnessStatus.Unknown, null);
        }

        var age = now - last;
        if (age < TimeSpan.Zero)
        {
            age = TimeSpan.Zero;
        }

        var status = age <= staleAfter ? FreshnessStatus.Live
            : age <= offlineAfter ? FreshnessStatus.Stale
            : FreshnessStatus.Offline;
        return new FreshnessResult(status, age);
    }
}
