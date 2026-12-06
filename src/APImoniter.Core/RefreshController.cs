namespace APImoniter.Core;

public sealed class RefreshController(IUsageSource source, TimeProvider clock)
{
    public static TimeSpan StaleAfter { get; } = TimeSpan.FromMinutes(1);

    private readonly Lock _gate = new();
    private DemoScenario _scenario = DemoScenario.Normal;
    private SuccessfulRefresh? _lastSuccess;
    private long _lastSuccessTimestamp;
    private bool _refreshFailed;
    private bool _stopped;
    private RefreshRequest? _current;
    private Task _tail = Task.CompletedTask;

    public RefreshState GetState()
    {
        lock (_gate)
        {
            bool expired = _lastSuccess is not null && clock.GetElapsedTime(_lastSuccessTimestamp) >= StaleAfter;
            return new RefreshState(_scenario, _lastSuccess, _current is not null, _refreshFailed, expired);
        }
    }

    public void SelectScenario(DemoScenario scenario)
    {
        lock (_gate)
        {
            if (_stopped || _scenario == scenario)
            {
                return;
            }

            _scenario = scenario;
            _refreshFailed = false;
            CancelCurrent();
        }
    }

    public Task RefreshAsync()
    {
        RefreshRequest request;
        Task predecessor;

        lock (_gate)
        {
            if (_stopped)
            {
                return Task.CompletedTask;
            }

            if (_current is not null)
            {
                return _current.Finished.Task;
            }

            request = new RefreshRequest(_scenario);
            predecessor = _tail;
            _tail = request.Finished.Task;
            _current = request;
            _refreshFailed = false;
        }

        return RunAsync(request, predecessor);
    }

    public void Stop()
    {
        lock (_gate)
        {
            _stopped = true;
            CancelCurrent();
        }
    }

    private void CancelCurrent()
    {
        if (_current is { } request)
        {
            _current = null;
            request.CancellationCallbacks = request.SourceCancellation.CancelAsync();
        }
    }

    private async Task RunAsync(RefreshRequest request, Task predecessor)
    {
        // A superseded read holds its place until it has actually exited.
        await predecessor.ConfigureAwait(false);
        UsageSnapshot? snapshot;

        try
        {
            CancellationToken token = request.SourceCancellation.Token;
            token.ThrowIfCancellationRequested();
            snapshot = await source.ReadAsync(request.Scenario, token).ConfigureAwait(false);
        }
        catch (Exception)
        {
            snapshot = null;
        }

        Task callbacks;
        lock (_gate)
        {
            if (_current == request)
            {
                _current = null;
                _refreshFailed = snapshot is null;
                if (snapshot is not null)
                {
                    _lastSuccess = new SuccessfulRefresh(request.Scenario, snapshot, clock.GetUtcNow());
                    _lastSuccessTimestamp = clock.GetTimestamp();
                }
            }

            callbacks = request.CancellationCallbacks;
        }

        // Cancellation of a superseded request cannot report a failure to the current state.
        await callbacks.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        request.SourceCancellation.Dispose();
        request.Finished.SetResult();
    }

    private sealed class RefreshRequest(DemoScenario scenario)
    {
        public DemoScenario Scenario { get; } = scenario;
        public CancellationTokenSource SourceCancellation { get; } = new();
        public TaskCompletionSource Finished { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public Task CancellationCallbacks { get; set; } = Task.CompletedTask;
    }
}
