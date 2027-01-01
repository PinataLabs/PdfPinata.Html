using System.Globalization;
using System.Runtime.Versioning;

namespace PdfPinata.Html.Engine;

/// <summary>
/// The thread one call works on, and what stops it: the caller's token and the time limit.
/// </summary>
/// <remarks>
/// The engine cannot be interrupted. So when the call is stopped while the engine has not yet been
/// given the caller's document, the caller gets its answer at once and the thread is left behind, to
/// end at the next thing the engine asks of its host. Once the thread has the document, the caller
/// waits for it, because nothing may touch the document after the call is over.
/// <para>
/// A browser has one thread, which the call then works on. No timer fires while it works, so the
/// clock is also read wherever the engine asks something of its host.
/// </para>
/// </remarks>
internal sealed class RenderRun
{
    private const int Preparing = 0, HasDocument = 1, LeftBehind = 2;

    // Long enough for the engine to ask for something, as it does all through its layout. A server whose calls are often cancelled then counts none.
    private static readonly TimeSpan TimeToStop = TimeSpan.FromSeconds(5);

    // Those of the whole process, because its processors and its memory are what they use.
    private static readonly List<RenderRun> LeftBehindRuns = [];

    private readonly CancellationTokenSource _stop;
    private readonly CancellationToken _caller;
    private readonly TimeSpan _timeLimit;
    private readonly long _started = TimeProvider.System.GetTimestamp();
    private int _state = Preparing;
    private long _leftAt;
    private bool _isDone;

    public RenderRun(TimeSpan timeLimit, CancellationToken caller)
    {
        _timeLimit = timeLimit;
        _caller = caller;
        _stop = CancellationTokenSource.CreateLinkedTokenSource(caller);
        Token = _stop.Token;
        _stop.CancelAfter(timeLimit);
    }

    public CancellationToken Token { get; }

    /// <summary>Whether the caller can have its answer, and its document back, while the work goes on.</summary>
    public bool CanBeLeftBehind => HasThreads && (_caller.CanBeCanceled || _timeLimit != Timeout.InfiniteTimeSpan);

    [UnsupportedOSPlatformGuard("browser")]
    public static bool HasThreads => !OperatingSystem.IsBrowser();

    private bool IsOver => Token.IsCancellationRequested || PassesTimeLimit(needed: TimeSpan.Zero);

    /// <exception cref="HtmlRenderLimitException">As many calls as the limit, or more, were left behind and do not end.</exception>
    public static void CheckLeftBehind(int limit)
    {
        int running;
        lock (LeftBehindRuns)
            running = LeftBehindRuns.Count(run => TimeProvider.System.GetElapsedTime(run._leftAt) > TimeToStop);
        if (running >= limit)
            throw new HtmlRenderLimitException(nameof(HtmlRenderOptions.LeftBehindLimit),
                $"The HTML was not rendered. Earlier calls that were stopped still work in the background: {running}. That reaches the LeftBehindLimit of {limit}.");
    }

    public Task<T> StartAsync<T>(Func<Task<T>> work)
    {
        if (!HasThreads)
            return WorkHereAsync(work);

        var answer = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        CancellationTokenRegistration leaving = default;
        var thread = new Thread(() =>
        {
            try
            {
                // Nothing in the work waits, so all of it runs here, on the stack the nesting was checked against.
                answer.TrySetResult(work().GetAwaiter().GetResult());
            }
            catch (Exception e)
            {
                answer.TrySetException(IsOver ? WhyStopped() : e);
            }
            finally
            {
                End();
            }
        }, NestingGuard.StackSize) { IsBackground = true, Name = "PdfPinata.Html" };
        leaving = Token.Register(() =>
        {
            if (Interlocked.CompareExchange(ref _state, LeftBehind, Preparing) != Preparing)
                return;
            Leave(thread);
            answer.TrySetException(WhyStopped());
        });
        try
        {
            thread.Start();
        }
        catch
        {
            End();
            throw;
        }
        return answer.Task;

        void End()
        {
            leaving.Dispose();
            _stop.Dispose();
            lock (LeftBehindRuns)
            {
                _isDone = true;
                LeftBehindRuns.Remove(this);
            }
        }
    }

    private void Leave(Thread thread)
    {
        lock (LeftBehindRuns)
        {
            if (_isDone)
                return;
            _leftAt = TimeProvider.System.GetTimestamp();
            LeftBehindRuns.Add(this);
        }
        _ = LowerPriorityAsync(thread);
    }

    /// <summary>
    /// Gives way to other work, which only Windows heeds. Not before the thread had its time to stop: on busy
    /// processors it would otherwise get no turn to do so, and the call would count as one that does not stop.
    /// </summary>
    private async Task LowerPriorityAsync(Thread thread)
    {
        await Task.Delay(TimeToStop).ConfigureAwait(false);
        lock (LeftBehindRuns)
        {
            if (!_isDone)
                thread.Priority = ThreadPriority.Lowest;
        }
    }

    /// <summary>
    /// What the caller's loader gives. On a thread of its own the call waits for it, and so stays on
    /// that thread, but no longer than the call lasts: a loader need not answer, nor heed its token.
    /// </summary>
    public ValueTask<T> ResultOfAsync<T>(Task<T> task) =>
        HasThreads ? new ValueTask<T>(task.WaitAsync(Token).GetAwaiter().GetResult()) : new ValueTask<T>(task.WaitAsync(Token));

    public void ThrowIfStopped()
    {
        if (IsOver)
            throw WhyStopped();
    }

    /// <summary>Takes the caller's document for the thread. From here on the caller waits for it.</summary>
    /// <param name="needed">How long the thread will need it. Where that passes the time limit, the call stops now.</param>
    public void TakeDocument(TimeSpan needed)
    {
        if (PassesTimeLimit(needed))
            throw PassedTimeLimit();
        if (Interlocked.CompareExchange(ref _state, HasDocument, Preparing) != Preparing)
            throw WhyStopped();
    }

    private async Task<T> WorkHereAsync<T>(Func<Task<T>> work)
    {
        try
        {
            return await work().ConfigureAwait(false);
        }
        catch (Exception) when (IsOver)
        {
            throw WhyStopped();
        }
        finally
        {
            _stop.Dispose();
        }
    }

    private bool PassesTimeLimit(TimeSpan needed) =>
        _timeLimit != Timeout.InfiniteTimeSpan && TimeProvider.System.GetElapsedTime(_started) + needed > _timeLimit;

    private Exception WhyStopped() => _caller.IsCancellationRequested ? new OperationCanceledException(_caller) : PassedTimeLimit();

    private HtmlRenderLimitException PassedTimeLimit() => new(nameof(HtmlRenderOptions.TimeLimit),
        string.Create(CultureInfo.InvariantCulture, $"The HTML cannot be rendered within the TimeLimit of {_timeLimit.TotalSeconds} seconds."));
}
