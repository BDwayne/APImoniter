using System.Collections.Immutable;

namespace APImoniter.Core;

public sealed class DemoUsageSource(TimeProvider clock) : IUsageSource
{
    private static readonly UsageWindow Window = new(
        new DateTimeOffset(2026, 12, 5, 0, 0, 0, TimeSpan.Zero),
        new DateTimeOffset(2026, 12, 6, 0, 0, 0, TimeSpan.Zero));

    private static readonly ImmutableArray<ModelUsage> NormalModels =
    [
        new("demo-general", 802, 241_900),
        new("demo-fast", 390, 102_480),
        new("demo-reason", 92, 42_100),
    ];

    public async Task<UsageSnapshot> ReadAsync(DemoScenario scenario, CancellationToken cancellationToken)
    {
        await Task.Delay(TimeSpan.FromMilliseconds(700), clock, cancellationToken).ConfigureAwait(false);

        UsageRecords? records = scenario switch
        {
            DemoScenario.Normal => new(1_284, 386_480, new UsageCost(4.28m, "USD"), NormalModels),
            DemoScenario.Zero => new(0, 0, new UsageCost(0m, "USD"), ImmutableArray<ModelUsage>.Empty),
            DemoScenario.NoRecords => null,
            DemoScenario.PartialUnknown => new(42, null, null, null),
            DemoScenario.Failure => throw new InvalidOperationException("Simulated refresh failure."),
            _ => throw new ArgumentOutOfRangeException(nameof(scenario)),
        };

        return new UsageSnapshot(Window, records);
    }
}
