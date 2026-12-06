namespace APImoniter.Core;

public sealed record SuccessfulRefresh(DemoScenario Scenario, UsageSnapshot Snapshot, DateTimeOffset CompletedAtUtc);

public sealed record RefreshState(
    DemoScenario Scenario,
    SuccessfulRefresh? LastSuccess,
    bool IsRefreshing,
    bool RefreshFailed,
    bool IsExpired);
