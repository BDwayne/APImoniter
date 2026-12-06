namespace APImoniter.Core;

public enum DemoScenario
{
    Normal,
    Zero,
    NoRecords,
    PartialUnknown,
    Failure,
}

public interface IUsageSource
{
    Task<UsageSnapshot> ReadAsync(DemoScenario scenario, CancellationToken cancellationToken);
}
