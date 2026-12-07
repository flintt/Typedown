namespace Typedown.MobileProtocol;

/// <summary>Where a document of the queue is.</summary>
public enum SendState { Waiting, Working, Sent, Failed, Canceled }

/// <summary>What stopped a document, by what the queue does next.</summary>
public enum SendFailure
{
    None,
    /// <summary>This document's own problem (its file gone, too large, not rendered): the next one goes on.</summary>
    Item,
    /// <summary>The relay or the storage not reached: tried once more, then the queue stops (no waiting out a timeout
    /// for each of the rest).</summary>
    Offline,
    /// <summary>The relay's uploads for today are used up: nothing more goes today, the queue stops.</summary>
    PerDay,
    /// <summary>The relay asks to wait (a burst): waited for when it is short, then once more; else the queue stops.</summary>
    RateLimited,
    /// <summary>The relay's space does not take this one: the next (a smaller one may fit) goes on.</summary>
    Space,
    /// <summary>Nothing can be sent as things are (the inbox lost, the storage's connection removed): the queue stops.</summary>
    Fatal,
}

/// <summary>How sending one document came out. <paramref name="Said"/>: the reader's words for a failure (null: the
/// queue's owner words it by its kind); <paramref name="Error"/>: what failed, for the owner (a dialog it owes).</summary>
public sealed record SendOutcome(SendFailure Failure, string? Said = null, TimeSpan? RetryAfter = null, Exception? Error = null)
{
    public static readonly SendOutcome Sent = new(SendFailure.None);
}

/// <summary>A document in the queue.</summary>
public sealed class SendQueueItem<T>(T payload)
{
    public T Payload { get; } = payload;
    public SendState State { get; internal set; } = SendState.Waiting;
    public SendFailure Failure { get; internal set; }
    public string? Said { get; internal set; }
    public Exception? Error { get; internal set; }
    /// <summary>Failed without being tried: the queue stopped before it (offline, the day's uploads used up).</summary>
    public bool NotTried { get; internal set; }
}

/// <summary>
/// The queue of documents on their way to the phone: one at a time, in order; documents added while it runs go to its
/// end. What a failure means for the rest is decided here (<see cref="SendFailure"/>), the sending itself is the
/// owner's (<c>send</c>). No interface and no network of its own, so every edge is tested without them.
///
/// Waiting -> Working -> Sent | Failed | Canceled. The run ends when no document waits: <see cref="Finished"/> gets
/// all of that run, and the queue is empty again.
/// </summary>
public sealed class SendQueue<T>(Func<SendQueueItem<T>, CancellationToken, Task<SendOutcome>> send, Func<TimeSpan, CancellationToken, Task>? delay = null)
{
    /// <summary>How long after a failure to reach the relay the document is tried once more.</summary>
    public static readonly TimeSpan OfflineRetry = TimeSpan.FromSeconds(3);
    /// <summary>The longest wait the relay may ask for that is waited out; a longer one stops the queue.</summary>
    public static readonly TimeSpan LongestWait = TimeSpan.FromSeconds(60);

    private readonly Func<TimeSpan, CancellationToken, Task> delay = delay ?? Task.Delay;
    private readonly object gate = new();
    private readonly List<SendQueueItem<T>> items = [];
    private CancellationTokenSource? stop;
    private Task run = Task.CompletedTask;

    /// <summary>Something changed (a document's state, the count, waiting for the relay): on the thread that changed it.</summary>
    public event Action? Changed;
    /// <summary>A run ended: every document of it with its result.</summary>
    public event Action<IReadOnlyList<SendQueueItem<T>>>? Finished;

    public bool Running { get; private set; }
    /// <summary>Waiting out the relay's "try again in n seconds".</summary>
    public bool WaitingForRelay { get; private set; }
    /// <summary>Cancel was asked for and the document under way has not stopped yet.</summary>
    public bool Stopping => Running && stop is { IsCancellationRequested: true };

    /// <summary>The documents of this run, done and to do.</summary>
    public IReadOnlyList<SendQueueItem<T>> Items { get { lock (gate) return items.ToList(); } }
    public int Total { get { lock (gate) return items.Count; } }
    /// <summary>The number of the document under way, from 1 (the documents done, when none is).</summary>
    public int Position { get { lock (gate) return Math.Min(items.Count, items.Count(i => i.State is not SendState.Waiting and not SendState.Working) + 1); } }
    /// <summary>The documents not sent yet (waiting or under way).</summary>
    public IReadOnlyList<T> Unsent { get { lock (gate) return items.Where(i => i.State is SendState.Waiting or SendState.Working).Select(i => i.Payload).ToList(); } }
    /// <summary>Done when the run under way has ended (at once when none runs).</summary>
    public Task Completion { get { lock (gate) return run; } }

    /// <summary>Documents for the queue: it starts when it was empty, else they wait behind those there.</summary>
    public void Add(IEnumerable<T> payloads)
    {
        lock (gate)
        {
            var added = payloads.Select(p => new SendQueueItem<T>(p)).ToList();
            if (added.Count == 0) return;
            // Added after a cancel, before the run has ended: they are not sent either (the run is over for the reader).
            if (Running && stop!.IsCancellationRequested) foreach (var item in added) item.State = SendState.Canceled;
            items.AddRange(added);
            if (!Running)
            {
                Running = true;
                stop = new CancellationTokenSource();
                run = RunAsync(stop.Token);
            }
        }
        Changed?.Invoke();
    }

    /// <summary>The document under way is stopped (its upload dropped) and the rest are not sent.</summary>
    public void Cancel()
    {
        lock (gate)
        {
            if (!Running || stop!.IsCancellationRequested) return;
            stop.Cancel();
        }
        Changed?.Invoke();
    }

    private SendQueueItem<T>? Next()
    {
        lock (gate) return items.FirstOrDefault(i => i.State == SendState.Waiting);
    }

    private void StopRest(SendFailure why)
    {
        lock (gate)
            foreach (var item in items.Where(i => i.State == SendState.Waiting))
            {
                item.State = SendState.Failed;
                item.Failure = why;
                item.NotTried = true;
            }
    }

    private void CancelRest()
    {
        lock (gate) foreach (var item in items.Where(i => i.State is SendState.Waiting or SendState.Working)) item.State = SendState.Canceled;
    }

    private async Task RunAsync(CancellationToken ct)
    {
        // Not on the caller's stack: Add returns first.
        await Task.Yield();
        try
        {
            while (Next() is { } item)
            {
                if (ct.IsCancellationRequested) { CancelRest(); break; }
                item.State = SendState.Working;
                Changed?.Invoke();
                var again = false;
                while (true)
                {
                    SendOutcome outcome;
                    try { outcome = await send(item, ct); }
                    catch (OperationCanceledException) when (ct.IsCancellationRequested) { CancelRest(); break; }
                    // The owner's send says what went wrong itself; one that throws is that document's problem.
                    catch (Exception e) { outcome = new SendOutcome(SendFailure.Item, null, null, e); }

                    if (outcome.Failure == SendFailure.None) { item.State = SendState.Sent; break; }
                    // Stopped by the reader while it was under way (a dropped upload reads as not reached): canceled, not failed.
                    if (ct.IsCancellationRequested) { CancelRest(); break; }
                    // Once more: after a moment when it was not reached, after the wait the relay asked for.
                    var wait = outcome.Failure == SendFailure.Offline ? OfflineRetry
                        : outcome.Failure == SendFailure.RateLimited && outcome.RetryAfter is { } asked && asked <= LongestWait ? asked
                        : (TimeSpan?)null;
                    if (!again && wait is { } pause && !ct.IsCancellationRequested)
                    {
                        again = true;
                        WaitingForRelay = outcome.Failure == SendFailure.RateLimited;
                        Changed?.Invoke();
                        try { await delay(pause, ct); }
                        catch (OperationCanceledException) when (ct.IsCancellationRequested) { WaitingForRelay = false; CancelRest(); break; }
                        WaitingForRelay = false;
                        Changed?.Invoke();
                        continue;
                    }
                    item.State = SendState.Failed;
                    item.Failure = outcome.Failure;
                    item.Said = outcome.Said;
                    item.Error = outcome.Error;
                    if (outcome.Failure is SendFailure.Offline or SendFailure.PerDay or SendFailure.RateLimited or SendFailure.Fatal)
                        StopRest(outcome.Failure);
                    break;
                }
                Changed?.Invoke();
            }
        }
        finally
        {
            List<SendQueueItem<T>> done;
            lock (gate)
            {
                // Anything still open (an exception of the queue's own) is not left waiting for ever.
                foreach (var item in items.Where(i => i.State is SendState.Waiting or SendState.Working)) item.State = SendState.Canceled;
                done = items.ToList();
                items.Clear();
                Running = false;
                WaitingForRelay = false;
                stop?.Dispose();
                stop = null;
            }
            try { Finished?.Invoke(done); }
            finally { Changed?.Invoke(); }
        }
    }
}
