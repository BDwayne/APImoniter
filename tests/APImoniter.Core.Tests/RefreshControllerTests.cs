using System.Collections.Immutable;
using System.Threading.Channels;
using APImoniter.Core;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace APImoniter.Core.Tests;

[TestClass]
public sealed class RefreshControllerTests
{
    private static readonly TimeSpan WaitTimeout = TimeSpan.FromSeconds(5);
    private static readonly DateTimeOffset Start = new(2026, 12, 6, 10, 0, 0, TimeSpan.Zero);
    private static readonly UsageSnapshot FirstSnapshot = new(
        new UsageWindow(Start.AddDays(-2), Start.AddDays(-1)), new UsageRecords(4, 20, null, null));
    private static readonly UsageSnapshot NextSnapshot = new(
        new UsageWindow(Start.AddDays(-1), Start),
        new UsageRecords(0, 0, new UsageCost(0m, "USD"), ImmutableArray<ModelUsage>.Empty));

    private readonly TestClock _clock = new();
    private readonly ControlledSource _source = new();
    private RefreshController _controller = null!;

    [TestInitialize]
    public void Initialize() => _controller = new RefreshController(_source, _clock);

    [TestMethod]
    public async Task ConcurrentTriggersShareOneInFlightRead()
    {
        var first = _controller.RefreshAsync();
        var read = await _source.NextAsync();
        var second = _controller.RefreshAsync();

        Assert.AreEqual(1, _source.Calls);
        Assert.IsTrue(_controller.GetState().IsRefreshing);
        Assert.IsFalse(second.IsCompleted);

        read.Succeed(FirstSnapshot);
        await Task.WhenAll(first, second).WaitAsync(WaitTimeout);
        var state = _controller.GetState();
        Assert.IsFalse(state.IsRefreshing);
        Assert.AreEqual(1, _source.Calls);
        Assert.AreSame(FirstSnapshot, state.LastSuccess?.Snapshot);
    }

    [TestMethod]
    public async Task ExpiryUsesTheSuccessTimeAndDoesNotStartNewReads()
    {
        var refresh = _controller.RefreshAsync();
        var read = await _source.NextAsync();
        _clock.Advance(TimeSpan.FromSeconds(10));
        read.Succeed(FirstSnapshot);
        await refresh.WaitAsync(WaitTimeout);
        var success = _controller.GetState().LastSuccess;

        Assert.IsNotNull(success);
        Assert.AreEqual(Start.AddSeconds(10), success.CompletedAtUtc);
        Assert.AreEqual(FirstSnapshot.Window, success.Snapshot.Window);
        _clock.Advance(RefreshController.StaleAfter - TimeSpan.FromTicks(1));
        Assert.IsFalse(_controller.GetState().IsExpired);
        _clock.Advance(TimeSpan.FromTicks(1));
        Assert.IsTrue(_controller.GetState().IsExpired);
        _clock.Advance(TimeSpan.FromHours(8));
        Assert.AreSame(success, _controller.GetState().LastSuccess);
        Assert.AreEqual(1, _source.Calls);
    }

    [TestMethod]
    public async Task ExpiryIgnoresUtcClockJumps()
    {
        var success = await SetFirstSuccessAsync();
        _clock.Advance(TimeSpan.FromSeconds(61));
        Assert.IsTrue(_controller.GetState().IsExpired);

        _clock.ShiftUtc(TimeSpan.FromSeconds(-120));
        var afterRollback = _controller.GetState();
        Assert.IsTrue(afterRollback.IsExpired, "A UTC rollback must not make an expired snapshot fresh.");
        Assert.AreSame(success, afterRollback.LastSuccess);
        Assert.AreEqual(1, _source.Calls);

        var refresh = _controller.RefreshAsync();
        var read = await _source.NextAsync();
        read.Succeed(NextSnapshot);
        await refresh.WaitAsync(WaitTimeout);
        var renewed = _controller.GetState();
        Assert.IsFalse(renewed.IsExpired);
        Assert.AreEqual(Start.AddSeconds(-59), renewed.LastSuccess?.CompletedAtUtc);

        _clock.Advance(TimeSpan.FromSeconds(1));
        _clock.ShiftUtc(TimeSpan.FromSeconds(120));
        var afterForwardJump = _controller.GetState();
        Assert.IsFalse(afterForwardJump.IsExpired, "A UTC jump forward must not expire a snapshot early.");
        Assert.AreSame(renewed.LastSuccess, afterForwardJump.LastSuccess);
        Assert.AreEqual(2, _source.Calls);
    }

    [TestMethod]
    public async Task LoadingAndFailureKeepTheLastSuccessAndItsInterval()
    {
        var success = await SetFirstSuccessAsync();
        _clock.Advance(TimeSpan.FromSeconds(20));
        _controller.SelectScenario(DemoScenario.Failure);

        var refresh = _controller.RefreshAsync();
        var read = await _source.NextAsync();
        Assert.AreEqual(DemoScenario.Failure, read.Scenario);
        Assert.IsTrue(_controller.GetState().IsRefreshing);
        Assert.AreSame(success, _controller.GetState().LastSuccess);

        read.Fail();
        await refresh.WaitAsync(WaitTimeout);
        var failed = _controller.GetState();
        Assert.IsFalse(failed.IsRefreshing);
        Assert.IsTrue(failed.RefreshFailed);
        Assert.IsFalse(failed.IsExpired);
        Assert.AreSame(success, failed.LastSuccess);
        Assert.AreEqual(Start, failed.LastSuccess?.CompletedAtUtc);
        Assert.AreEqual(FirstSnapshot.Window, failed.LastSuccess?.Snapshot.Window);

        _clock.Advance(RefreshController.StaleAfter - TimeSpan.FromSeconds(20));
        Assert.IsTrue(_controller.GetState().IsExpired);
    }

    [TestMethod]
    public async Task FailureBeforeTheFirstSuccessHasNoSnapshot()
    {
        _controller.SelectScenario(DemoScenario.Failure);
        var refresh = _controller.RefreshAsync();
        var read = await _source.NextAsync();
        read.Fail();
        await refresh.WaitAsync(WaitTimeout);

        var state = _controller.GetState();
        Assert.IsTrue(state.RefreshFailed);
        Assert.IsFalse(state.IsRefreshing);
        Assert.IsFalse(state.IsExpired);
        Assert.IsNull(state.LastSuccess);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task ScenarioChangeCancelsAndIgnoresLateCompletion(bool failLate)
    {
        var success = await SetFirstSuccessAsync();
        _clock.Advance(TimeSpan.FromSeconds(20));
        var prior = _controller.RefreshAsync();
        var oldRead = await _source.NextAsync();
        _controller.SelectScenario(DemoScenario.Zero);
        var replacement = _controller.RefreshAsync();

        Assert.IsTrue(oldRead.Token.IsCancellationRequested);
        Assert.AreEqual(2, _source.Calls);
        _clock.Advance(RefreshController.StaleAfter - TimeSpan.FromSeconds(20));
        Complete(oldRead, failLate, NextSnapshot);
        await prior.WaitAsync(WaitTimeout);
        var newRead = await _source.NextAsync();
        var duringReplacement = _controller.GetState();
        Assert.AreEqual(DemoScenario.Zero, newRead.Scenario);
        Assert.IsTrue(duringReplacement.IsRefreshing);
        Assert.IsFalse(duringReplacement.RefreshFailed);
        Assert.AreSame(success, duringReplacement.LastSuccess);
        Assert.IsTrue(duringReplacement.IsExpired);

        newRead.Succeed(NextSnapshot);
        await replacement.WaitAsync(WaitTimeout);
        var final = _controller.GetState();
        Assert.AreSame(NextSnapshot, final.LastSuccess?.Snapshot);
        Assert.AreEqual(DemoScenario.Zero, final.LastSuccess?.Scenario);
        Assert.IsFalse(final.IsRefreshing);
        Assert.IsFalse(final.RefreshFailed);
        Assert.IsFalse(final.IsExpired);
    }

    [TestMethod]
    public async Task ASecondScenarioChangeSkipsTheSupersededQueuedRead()
    {
        var first = _controller.RefreshAsync();
        var oldRead = await _source.NextAsync();
        _controller.SelectScenario(DemoScenario.Zero);
        var superseded = _controller.RefreshAsync();
        _controller.SelectScenario(DemoScenario.PartialUnknown);
        var latest = _controller.RefreshAsync();

        oldRead.Succeed(FirstSnapshot);
        await Task.WhenAll(first, superseded).WaitAsync(WaitTimeout);
        var latestRead = await _source.NextAsync();
        Assert.AreEqual(2, _source.Calls);
        Assert.AreEqual(DemoScenario.PartialUnknown, latestRead.Scenario);
        Assert.IsNull(_controller.GetState().LastSuccess);

        latestRead.Succeed(NextSnapshot);
        await latest.WaitAsync(WaitTimeout);
        Assert.AreSame(NextSnapshot, _controller.GetState().LastSuccess?.Snapshot);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task StopCancelsTheReadAndIgnoresLateCompletion(bool failLate)
    {
        var success = await SetFirstSuccessAsync();
        _clock.Advance(TimeSpan.FromSeconds(20));
        var pending = _controller.RefreshAsync();
        var read = await _source.NextAsync();

        _controller.Stop();
        Assert.IsTrue(read.Token.IsCancellationRequested);
        _clock.Advance(RefreshController.StaleAfter - TimeSpan.FromSeconds(20));
        Complete(read, failLate, NextSnapshot);
        await pending.WaitAsync(WaitTimeout);
        _controller.SelectScenario(DemoScenario.Failure);
        await _controller.RefreshAsync().WaitAsync(WaitTimeout);

        var final = _controller.GetState();
        Assert.AreEqual(2, _source.Calls);
        Assert.AreEqual(DemoScenario.Normal, final.Scenario);
        Assert.IsFalse(final.IsRefreshing);
        Assert.IsFalse(final.RefreshFailed);
        Assert.AreSame(success, final.LastSuccess);
        Assert.IsTrue(final.IsExpired);
    }

    private async Task<SuccessfulRefresh> SetFirstSuccessAsync()
    {
        var refresh = _controller.RefreshAsync();
        var request = await _source.NextAsync();
        request.Succeed(FirstSnapshot);
        await refresh.WaitAsync(WaitTimeout);
        var success = _controller.GetState().LastSuccess;
        Assert.IsNotNull(success);
        return success;
    }

    private static void Complete(PendingRead read, bool fail, UsageSnapshot snapshot)
    {
        if (fail)
        {
            read.Fail();
        }
        else
        {
            read.Succeed(snapshot);
        }
    }

    private sealed class TestClock : TimeProvider
    {
        private long _elapsedTicks;
        private TimeSpan _utcAdjustment;

        public override long TimestampFrequency => TimeSpan.TicksPerSecond;
        public override long GetTimestamp() => _elapsedTicks;
        public override DateTimeOffset GetUtcNow() => Start.AddTicks(_elapsedTicks) + _utcAdjustment;

        public void Advance(TimeSpan duration) => _elapsedTicks += duration.Ticks;
        public void ShiftUtc(TimeSpan adjustment) => _utcAdjustment += adjustment;
    }

    private sealed class ControlledSource : IUsageSource
    {
        private readonly Channel<PendingRead> _started = Channel.CreateUnbounded<PendingRead>();
        private int _calls;

        public int Calls => Volatile.Read(ref _calls);

        public Task<UsageSnapshot> ReadAsync(DemoScenario scenario, CancellationToken cancellationToken)
        {
            var read = new PendingRead(scenario, cancellationToken);
            Interlocked.Increment(ref _calls);
            _started.Writer.TryWrite(read);
            return read.Completion;
        }

        public Task<PendingRead> NextAsync() => _started.Reader.ReadAsync().AsTask().WaitAsync(WaitTimeout);
    }

    // This source deliberately finishes on demand even after its token is cancelled.
    private sealed class PendingRead(DemoScenario scenario, CancellationToken token)
    {
        private readonly TaskCompletionSource<UsageSnapshot> _completion = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public DemoScenario Scenario { get; } = scenario;
        public CancellationToken Token { get; } = token;
        public Task<UsageSnapshot> Completion => _completion.Task;
        public void Succeed(UsageSnapshot snapshot) => _completion.SetResult(snapshot);
        public void Fail() => _completion.SetException(new InvalidOperationException("Simulated failure."));
    }
}
