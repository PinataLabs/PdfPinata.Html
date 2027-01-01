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

    private readonly CancellationTokenSource _stop;
    private readonly CancellationToken _caller;
    private readonly TimeSpan _timeLimit;
    private readonly long _started = TimeProvider.System.GetTimestamp();
    private int _state = Preparing;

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
    private static bool HasThreads => !OperatingSystem.IsBrowser();

    private bool IsOver => Token.IsCancellationRequested || PassesTimeLimit(needed: TimeSpan.Zero);

    public Task<T> StartAsync<T>(Func<Task<T>> work)
    {
        if (!HasThreads)
            return WorkHereAsync(work);

        var answer = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        var leaving = Token.Register(() =>
        {
            if (Interlocked.CompareExchange(ref _state, LeftBehind, Preparing) == Preparing)
                answer.TrySetException(WhyStopped());
        });
        new Thread(() =>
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
                leaving.Dispose();
                _stop.Dispose();
            }
        }, NestingGuard.StackSize) { IsBackground = true, Name = "PdfPinata.Html" }.Start();
        return answer.Task;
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
