using System.Collections.Immutable;

namespace APImoniter.Core;

public sealed record UsageWindow
{
    public UsageWindow(DateTimeOffset startInclusive, DateTimeOffset endExclusive)
    {
        if (endExclusive <= startInclusive)
        {
            throw new ArgumentOutOfRangeException(nameof(endExclusive));
        }

        StartInclusive = startInclusive;
        EndExclusive = endExclusive;
    }

    public DateTimeOffset StartInclusive { get; }
    public DateTimeOffset EndExclusive { get; }
}

public sealed record UsageCost(decimal Amount, string Currency);

public sealed record ModelUsage(string Model, long? Requests, long? Tokens);

public sealed record UsageRecords(
    long? Requests,
    long? Tokens,
    UsageCost? Cost,
    ImmutableArray<ModelUsage>? Models);

// A successful query can confirm that the interval contains no records.
public sealed record UsageSnapshot(UsageWindow Window, UsageRecords? Records);
