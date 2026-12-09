namespace HarbourWindow.Core.Observations;

/// <summary>One accepted-or-not reading, in canonical units.</summary>
public readonly record struct Reading(short VariableId, DateTimeOffset ObservedAt, double Value);

/// <summary>The readings that passed, how many were rejected, and the station's new <c>last_observation_at</c>.</summary>
public sealed record AcceptedBatch(IReadOnlyList<Reading> Accepted, int RejectedFuture, DateTimeOffset? LastObservationAt);

public static class ObservationRules
{
    /// <summary>
    /// How far ahead of the server's clock a reading may be stamped. Small clock drift is fine;
    /// anything later is a bad sensor clock.
    /// </summary>
    public static readonly TimeSpan MaxFutureSkew = TimeSpan.FromMinutes(10);

    /// <summary>
    /// Drops readings stamped more than <see cref="MaxFutureSkew"/> after <paramref name="now"/>, then
    /// computes the station's <c>last_observation_at</c> from the ACCEPTED readings only. Otherwise one
    /// bad clock would mark a station live forever and push the fetch window past the real data. The
    /// result never moves backwards: an older batch keeps <paramref name="previousLastObservationAt"/>.
    /// </summary>
    public static AcceptedBatch Accept(
        IEnumerable<Reading> readings, DateTimeOffset? previousLastObservationAt, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(readings);

        var limit = now + MaxFutureSkew;
        var accepted = new List<Reading>();
        var rejected = 0;
        var last = previousLastObservationAt;

        foreach (var reading in readings)
        {
            if (reading.ObservedAt > limit)
            {
                rejected++;
                continue;
            }

            accepted.Add(reading);
            if (last is null || reading.ObservedAt > last)
            {
                last = reading.ObservedAt;
            }
        }

        return new AcceptedBatch(accepted, rejected, last);
    }
}
