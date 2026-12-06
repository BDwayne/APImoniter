using APImoniter.Core;
using Microsoft.Extensions.Time.Testing;
using Microsoft.VisualStudio.TestTools.UnitTesting;

[assembly: Parallelize(Scope = ExecutionScope.MethodLevel)]

namespace APImoniter.Core.Tests;

[TestClass]
public sealed class DemoUsageSourceTests
{
    [TestMethod]
    public async Task NormalScenarioHasMatchingTotalsAndExplicitUtcWindow()
    {
        var snapshot = await ReadAsync(DemoScenario.Normal);
        Assert.IsNotNull(snapshot.Records);
        Assert.AreEqual<long?>(1_284, snapshot.Records.Requests);
        Assert.AreEqual<long?>(386_480, snapshot.Records.Tokens);
        Assert.AreEqual(new UsageCost(4.28m, "USD"), snapshot.Records.Cost);
        Assert.IsNotNull(snapshot.Records.Models);
        var models = snapshot.Records.Models.Value;
        Assert.HasCount(3, models);
        Assert.AreEqual(snapshot.Records.Requests, models.Sum(model => model.Requests));
        Assert.AreEqual(snapshot.Records.Tokens, models.Sum(model => model.Tokens));
        Assert.AreEqual(new DateTimeOffset(2026, 12, 5, 0, 0, 0, TimeSpan.Zero), snapshot.Window.StartInclusive);
        Assert.AreEqual(new DateTimeOffset(2026, 12, 6, 0, 0, 0, TimeSpan.Zero), snapshot.Window.EndExclusive);
        Assert.AreEqual(TimeSpan.Zero, snapshot.Window.StartInclusive.Offset);
        Assert.AreEqual(TimeSpan.Zero, snapshot.Window.EndExclusive.Offset);
    }

    [TestMethod]
    public async Task ZeroScenarioReturnsKnownZeroValuesAndAnEmptyModelBreakdown()
    {
        var snapshot = await ReadAsync(DemoScenario.Zero);
        Assert.IsNotNull(snapshot.Records);
        Assert.AreEqual<long?>(0, snapshot.Records.Requests);
        Assert.AreEqual<long?>(0, snapshot.Records.Tokens);
        Assert.AreEqual(new UsageCost(0m, "USD"), snapshot.Records.Cost);
        Assert.AreEqual<int?>(0, snapshot.Records.Models?.Length);
    }

    [TestMethod]
    public async Task NoRecordsScenarioStillHasAValidQueryWindow()
    {
        var snapshot = await ReadAsync(DemoScenario.NoRecords);
        Assert.IsNull(snapshot.Records);
        Assert.IsTrue(snapshot.Window.StartInclusive < snapshot.Window.EndExclusive);
    }

    [TestMethod]
    public async Task PartialScenarioDistinguishesUnknownMetricsFromKnownRequests()
    {
        var snapshot = await ReadAsync(DemoScenario.PartialUnknown);
        Assert.IsNotNull(snapshot.Records);
        Assert.AreEqual<long?>(42, snapshot.Records.Requests);
        Assert.IsNull(snapshot.Records.Tokens);
        Assert.IsNull(snapshot.Records.Cost);
        Assert.IsNull(snapshot.Records.Models);
    }

    [TestMethod]
    public async Task FailureScenarioFailsTheRead()
    {
        await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => ReadAsync(DemoScenario.Failure));
    }

    [TestMethod]
    public async Task CancellingTheDemoReadEndsItsDelayWithoutAdvancingTime()
    {
        var clock = new FakeTimeProvider();
        using var cancellation = new CancellationTokenSource();
        var read = new DemoUsageSource(clock).ReadAsync(DemoScenario.Normal, cancellation.Token);

        Assert.IsFalse(read.IsCompleted);
        cancellation.Cancel();
        await Assert.ThrowsAsync<OperationCanceledException>(() => read);
    }

    [TestMethod]
    [DataRow(0)]
    [DataRow(-1)]
    public void UsageWindowRejectsNonIncreasingBounds(int hours)
    {
        var start = new DateTimeOffset(2026, 12, 5, 0, 0, 0, TimeSpan.Zero);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new UsageWindow(start, start.AddHours(hours)));
    }

    private static async Task<UsageSnapshot> ReadAsync(DemoScenario scenario)
    {
        var clock = new FakeTimeProvider();
        var read = new DemoUsageSource(clock).ReadAsync(scenario, CancellationToken.None);
        Assert.IsFalse(read.IsCompleted);
        clock.Advance(TimeSpan.FromSeconds(1));
        return await read;
    }
}
